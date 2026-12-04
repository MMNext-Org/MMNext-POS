using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraReports.UI;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;
using DevExpress.XtraBars;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Dialog for creating a new sale with line items, with SaleTemp integration for live draft/hold/resume.
    /// </summary>
    public class NewSaleForm : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly ISaleTempService _saleTempService;
        private readonly ISaleTempDetailService _saleTempDetailService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly ITaxRateService _taxRateService;
        private readonly ITranslationService _translationService;
        private readonly NonReentrantOperationGate _saleSubmissionGate = new();

        // UI Controls
        private LookUpEdit _customerLookup = null!;
        private DevExpress.XtraGrid.GridControl _detailsGrid = null!;
        private GridView _detailsView = null!;
        private SimpleButton _addLineButton = null!;
        private SimpleButton _removeLineButton = null!;
        private SimpleButton _saveButton = null!;
        private SimpleButton _cancelButton = null!;
        private SimpleButton _holdButton = null!;
        private SimpleButton _printButton = null!;
        private LabelControl _totalLabel = null!;
        private NumericUpDown _amountTenderedInput = null!;
        private System.Windows.Forms.ComboBox _paymentMethodBox = null!;
        private LabelControl _settlementSummaryLabel = null!;
        private TextEdit _searchProductBox = null!;
        private ProgressBarControl _progressBar = null!;
        private BindingList<SaleDetailViewModel> _lineItems = new();
        private bool _isUpdatingSettlementInput;
        private bool _tenderAmountManuallyChanged;
        private decimal _customerTaxRate;
        private int? _taxRateCustomerId;
        private int _taxRateRequestVersion;
        private bool _isLoadingCustomerTaxRate;
        private bool _customerTaxRateLookupFailed;
        private SaleSubmissionSnapshot? _pendingSaleSubmission;

        // Cache for products (for lookup)
        private List<Product> _allProducts = new();

        // SaleTemp integration
        private SaleTemp? _currentDraft = null;
        private bool _isResumingDraft = false;

        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            ISaleTempDetailService saleTempDetailService,
            IProductService productService,
            ICustomerService customerService,
            ITaxRateService taxRateService,
            ITranslationService translationService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _saleTempDetailService = saleTempDetailService ?? throw new ArgumentNullException(nameof(saleTempDetailService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _taxRateService = taxRateService ?? throw new ArgumentNullException(nameof(taxRateService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));

            InitializeComponent();
            this.Load += async (s, e) => await LoadReferenceDataAsync();
        }

        // Overload for resuming a draft
        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            ISaleTempDetailService saleTempDetailService,
            IProductService productService,
            ICustomerService customerService,
            ITaxRateService taxRateService,
            ITranslationService translationService,
            SaleTemp draft) : this(salesService, saleTempService, saleTempDetailService, productService, customerService, taxRateService, translationService)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _isResumingDraft = true;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (!e.Cancel && _pendingSaleSubmission is not null)
            {
                e.Cancel = true;
                ShowInfo("This sale's save result is unresolved. Reconnect to the database and choose Retry Save; the original sale request will be reused.");
            }
        }

        /// <summary>
        /// Sets the draft to resume after the form is created.
        /// </summary>
        public void SetDraft(SaleTemp draft)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _isResumingDraft = true;

            // If the form is already loaded, load the draft immediately
            if (IsHandleCreated)
            {
                _ = LoadDraftAsync();
            }
        }

        private void InitializeComponent()
        {
            this.Text = "New Sale";
            this.Size = new Size(900, 650);
            this.MinimumSize = new Size(800, 550);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.KeyPreview = true;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 5,
                Padding = new Padding(10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Header
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));  // Payment
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Buttons

            // Header panel (Customer + Product search)
            var headerPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };

            var customerLabel = new LabelControl
            {
                Text = "Customer:",
                Location = new Point(10, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(80, 25)
            };

            _customerLookup = new LookUpEdit
            {
                Location = new Point(100, 12),
                Width = 300,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    SearchMode = SearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0
                }
            };
            _customerLookup.Properties.Columns.Add(new LookUpColumnInfo("Name", "Name"));
            _customerLookup.ToolTip = "Select a customer for this sale";
            _customerLookup.Properties.Columns.Add(new LookUpColumnInfo("Phone", "Phone"));
            _customerLookup.EditValueChanged += async (s, e) => await RefreshCustomerTaxRateAsync();

            var productSearchLabel = new LabelControl
            {
                Text = "Product:",
                Location = new Point(420, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(80, 25)
            };

            _searchProductBox = new TextEdit
            {
                Location = new Point(500, 12),
                Width = 300,
                Properties = { NullValuePrompt = "Type product name or SKU, or scan barcode..." }
            };
            _searchProductBox.ToolTip = "Type product name or SKU, or scan a barcode";
            _searchProductBox.EditValueChanged += (s, e) => FilterProducts();

            headerPanel.Controls.Add(customerLabel);
            headerPanel.Controls.Add(_customerLookup);
            headerPanel.Controls.Add(productSearchLabel);
            headerPanel.Controls.Add(_searchProductBox);

            // Details Grid
            _detailsGrid = new DevExpress.XtraGrid.GridControl
            {
                Dock = DockStyle.Fill
            };

            _detailsView = new GridView(_detailsGrid)
            {
                OptionsSelection = { MultiSelect = false },
                OptionsView = { ShowGroupPanel = false, EnableAppearanceEvenRow = true, EnableAppearanceOddRow = true },
                GridControl = _detailsGrid
            };

            _detailsGrid.MainView = _detailsView;
            _detailsGrid.ViewCollection.Add(_detailsView);

            // Configure columns
            _detailsView.Columns.Clear();
            _detailsView.Columns.AddRange(new[]
            {
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "ProductName",
                    Caption = "Product",
                    Width = 250,
                    Visible = true,
                    OptionsColumn = { ReadOnly = true }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "Sku",
                    Caption = "SKU",
                    Width = 100,
                    Visible = true,
                    OptionsColumn = { ReadOnly = true }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "Quantity",
                    Caption = "Qty",
                    Width = 70,
                    Visible = true,
                    ColumnEdit = new RepositoryItemSpinEdit { MinValue = 1, MaxValue = 9999 }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "UnitPrice",
                    Caption = "Unit Price",
                    Width = 100,
                    Visible = true,
                    DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric },
                    ColumnEdit = new RepositoryItemSpinEdit() { MinValue = 0, MaxValue = 999999 }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "DiscountAmount",
                    Caption = "Discount",
                    Width = 90,
                    Visible = true,
                    DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric },
                    OptionsColumn = { ReadOnly = true }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "TaxAmount",
                    Caption = "Tax",
                    Width = 90,
                    Visible = true,
                    DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric },
                    OptionsColumn = { ReadOnly = true }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "LineTotal",
                    Caption = "Line Total",
                    Width = 120,
                    Visible = true,
                    DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric },
                    OptionsColumn = { ReadOnly = true }
                },
                new DevExpress.XtraGrid.Columns.GridColumn
                {
                    FieldName = "AvailableStock",
                    Caption = "Stock",
                    Width = 70,
                    Visible = true,
                    OptionsColumn = { ReadOnly = true }
                }
            });

            _detailsView.CellValueChanged += DetailsView_CellValueChanged;
            _detailsView.CellValueChanging += DetailsView_CellValueChanging;

            _detailsGrid.DataSource = _lineItems;

            // Buttons for adding/removing lines
            var lineButtonsPanel = new PanelControl
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                BorderStyle = BorderStyles.NoBorder
            };

            _addLineButton = new SimpleButton
            {
                Text = "Add Product",
                Location = new Point(10, 5),
                Width = 120,
                Height = 30
            };
            _addLineButton.ToolTip = "Add a product line to the sale";
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _removeLineButton = new SimpleButton
            {
                Text = "Remove Line",
                Location = new Point(140, 5),
                Width = 120,
                Height = 30
            };
            _removeLineButton.ToolTip = "Remove the selected product line";
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();

            lineButtonsPanel.Controls.Add(_addLineButton);
            lineButtonsPanel.Controls.Add(_removeLineButton);

            // Total label panel
            var totalPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };

            _totalLabel = new LabelControl
            {
                Text = "Total: 0.00",
                Appearance = { Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Color.DarkGreen },
                Location = new Point(10, 5),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(300, 30)
            };
            totalPanel.Controls.Add(_totalLabel);

            var paymentPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };

            var tenderLabel = new LabelControl
            {
                Text = "Received:",
                Location = new Point(10, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(75, 22)
            };
            _amountTenderedInput = new NumericUpDown
            {
                Location = new Point(85, 11),
                Width = 145,
                DecimalPlaces = 2,
                Minimum = 0m,
                Maximum = 999999999.99m,
                Increment = 1m,
                ThousandsSeparator = true
            };
            _amountTenderedInput.ValueChanged += (s, e) =>
            {
                if (!_isUpdatingSettlementInput)
                {
                    _tenderAmountManuallyChanged = true;
                    UpdateSettlementSummary();
                }
            };

            var paymentMethodLabel = new LabelControl
            {
                Text = "Method:",
                Location = new Point(245, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(65, 22)
            };
            _paymentMethodBox = new System.Windows.Forms.ComboBox
            {
                Location = new Point(310, 11),
                Width = 130,
                DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList
            };
            _paymentMethodBox.Items.AddRange(new object[] { "Cash", "Card", "Mobile", "Bank" });
            _paymentMethodBox.SelectedItem = "Cash";
            _paymentMethodBox.SelectedIndexChanged += (s, e) => UpdateSettlementSummary();

            _settlementSummaryLabel = new LabelControl
            {
                Text = "Balance due: 0.00    Change: 0.00",
                Location = new Point(455, 15),
                AutoSizeMode = LabelAutoSizeMode.None,
                Size = new Size(410, 22)
            };
            paymentPanel.Controls.Add(tenderLabel);
            paymentPanel.Controls.Add(_amountTenderedInput);
            paymentPanel.Controls.Add(paymentMethodLabel);
            paymentPanel.Controls.Add(_paymentMethodBox);
            paymentPanel.Controls.Add(_settlementSummaryLabel);

            // Bottom buttons
            var buttonPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyles.NoBorder
            };

            _saveButton = new SimpleButton
            {
                Text = "Save Sale",
                Location = new Point(10, 15),
                Width = 120,
                Height = 35
            };
            _saveButton.ToolTip = "Save the current sale";
            _saveButton.Click += async (s, e) => await SaveSaleAsync();

            _holdButton = new SimpleButton
            {
                Text = "Hold Draft",
                Location = new Point(140, 15),
                Width = 100,
                Height = 35
            };
            _holdButton.ToolTip = "Hold the current draft for later resumption";
            _holdButton.Click += async (s, e) => await HoldDraftAsync();

            _printButton = new SimpleButton
            {
                Text = "Preview Receipt",
                Location = new Point(250, 15),
                Width = 100,
                Height = 35,
                Enabled = false
            };
            _printButton.ToolTip = "Preview a draft receipt; completed sales open their receipt preview after saving";
            _printButton.Click += async (s, e) => await PrintReceiptAsync();

            _cancelButton = new SimpleButton
            {
                Text = "Cancel",
                Location = new Point(360, 15),
                Width = 100,
                Height = 35
            };
            _cancelButton.ToolTip = "Cancel the current sale and close the form";
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_saveButton);
            buttonPanel.Controls.Add(_holdButton);
            buttonPanel.Controls.Add(_printButton);
            buttonPanel.Controls.Add(_cancelButton);

            // Progress indicator
            _progressBar = new ProgressBarControl
            {
                Dock = DockStyle.Fill
            };
            buttonPanel.Controls.Add(_progressBar);

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(totalPanel, 0, 2);
            mainLayout.Controls.Add(paymentPanel, 0, 3);
            mainLayout.Controls.Add(buttonPanel, 0, 4);

            this.Controls.Add(mainLayout);
            this.Controls.Add(lineButtonsPanel);
        }

        private async Task LoadReferenceDataAsync()
        {
            try
            {
                ShowProgress("Loading reference data...");
                SetWaitCursor(true);

                // Load customers
                var customers = await _customerService.GetAllAsync(CancellationToken);
                _customerLookup.Properties.DataSource = customers;

                // Load products for lookup
                _allProducts = (await _productService.GetAllAsync(CancellationToken))
                    .Where(p => p.IsActive && !p.IsDeleted)
                    .ToList();

                // If resuming a draft, load it
                if (_isResumingDraft && _currentDraft != null)
                {
                    await LoadDraftAsync();
                }
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load reference data: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
            }
        }

        private async Task LoadDraftAsync()
        {
            if (_currentDraft == null) return;

            try
            {
                ShowProgress("Loading draft...");
                SetWaitCursor(true);

                // Load customer
                if (_currentDraft.CustomerId.HasValue)
                {
                    _customerLookup.EditValue = _currentDraft.CustomerId.Value;
                }

                var details = await _saleTempDetailService.GetBySaleTempIdAsync(_currentDraft.Id, CancellationToken);
                _lineItems.Clear();
                foreach (var detail in details)
                {
                    var product = _allProducts.FirstOrDefault(candidate => candidate.Id == detail.ProductId);
                    _lineItems.Add(new SaleDetailViewModel
                    {
                        ProductId = detail.ProductId,
                        ProductName = product?.Name ?? $"Unavailable product #{detail.ProductId}",
                        Sku = product?.Sku ?? string.Empty,
                        Quantity = detail.Quantity,
                        UnitPrice = detail.UnitPrice,
                        DiscountAmount = detail.DiscountAmount,
                        TaxAmount = detail.TaxAmount,
                        AvailableStock = product?.StockQuantity ?? 0
                    });
                }

                _detailsGrid.RefreshDataSource();
                UpdateTotal();
                _printButton.Enabled = _lineItems.Any();
                if (_lineItems.Count == 0)
                    ShowInfo("This held sale has no saved product lines. Add items before saving it as a sale.");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load draft: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
            }
        }

        private void FilterProducts()
        {
            // Could implement a dropdown popup with filtered products
            // For now, we'll use a simple approach - the user types and presses Enter or clicks Add Product
        }

        private async Task AddProductLineAsync()
        {
            var searchText = _searchProductBox.EditValue?.ToString()?.Trim();
            if (string.IsNullOrEmpty(searchText))
            {
                ShowInfo("Please enter a product name or SKU, or scan a barcode.");
                return;
            }

            var availableProducts = _allProducts.Where(p => p.IsActive && !p.IsDeleted).AsQueryable();
            var matches = ProductCatalogSearch.Apply(availableProducts, searchText).ToList();

            if (!matches.Any())
            {
                ShowInfo($"No product found matching '{searchText}'.");
                return;
            }

            Product selectedProduct;
            if (matches.Count == 1)
            {
                selectedProduct = matches[0];
            }
            else
            {
                // Show selection dialog
                using var selector = new ProductSelectorForm(matches);
                if (selector.ShowDialog(this) != DialogResult.OK || selector.SelectedProduct == null)
                    return;
                selectedProduct = selector.SelectedProduct;
            }

            Product? currentProduct;
            try
            {
                currentProduct = await _productService.GetByIdAsync(selectedProduct.Id, CancellationToken);
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                ShowError($"Unable to verify product availability: {ex.Message}");
                return;
            }

            if (currentProduct == null || !currentProduct.IsActive || currentProduct.IsDeleted)
            {
                ShowInfo($"Product '{selectedProduct.Name}' is no longer available for sale.");
                return;
            }
            selectedProduct = currentProduct;

            // Check if already in lines
            var existing = _lineItems.FirstOrDefault(l => l.ProductId == selectedProduct.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _searchProductBox.EditValue = null;
                _detailsView.RefreshData();
                UpdateTotal();
                return;
            }

            // Add new line
            var line = new SaleDetailViewModel
            {
                ProductId = selectedProduct.Id,
                ProductName = selectedProduct.Name,
                Sku = selectedProduct.Sku,
                Quantity = 1,
                UnitPrice = selectedProduct.Price,
                AvailableStock = selectedProduct.StockQuantity
            };

            _lineItems.Add(line);
            _searchProductBox.EditValue = null;
            _detailsView.BestFitColumns();
            UpdateTotal();
        }

        private void RemoveSelectedLine()
        {
            var rowHandle = _detailsView.FocusedRowHandle;
            if (rowHandle >= 0)
            {
                var line = _detailsView.GetRow(rowHandle) as SaleDetailViewModel;
                if (line != null)
                {
                    _lineItems.Remove(line);
                    UpdateTotal();
                }
            }
        }

        private void DetailsView_CellValueChanging(object sender, DevExpress.XtraGrid.Views.Base.CellValueChangedEventArgs e)
        {
            // CellValueChangedEventArgs has no Handled property; quantity validation is
            // enforced in CellValueChanged by clamping the committed value instead.
        }

        private void DetailsView_CellValueChanged(object sender, DevExpress.XtraGrid.Views.Base.CellValueChangedEventArgs e)
        {
            if (e.Column.FieldName == "Quantity")
            {
                var line = _detailsView.GetRow(e.RowHandle) as SaleDetailViewModel;
                if (line != null)
                {
                    if (line.Quantity > line.AvailableStock)
                    {
                        // Clamp the committed value to available stock.
                        line.Quantity = Math.Max(1, line.AvailableStock);
                        _detailsView.SetRowCellValue(e.RowHandle, "Quantity", line.Quantity);
                        ShowInfo($"Insufficient stock. Available: {line.AvailableStock}");
                    }
                    _detailsView.RefreshRow(e.RowHandle);
                    UpdateTotal();
                }
            }
            else if (e.Column.FieldName == "UnitPrice")
            {
                var line = _detailsView.GetRow(e.RowHandle) as SaleDetailViewModel;
                if (line != null)
                {
                    // Discount and tax are recalculated from the edited price; refresh row + total.
                    _detailsView.RefreshRow(e.RowHandle);
                    UpdateTotal();
                }
            }
        }

        private void UpdateTotal()
        {
            if (_isLoadingCustomerTaxRate)
            {
                _totalLabel.Text = "Total: calculating...";
                _settlementSummaryLabel.Text = "Calculating customer tax...";
                return;
            }
            if (_customerTaxRateLookupFailed)
            {
                _totalLabel.Text = "Total: unavailable";
                _settlementSummaryLabel.Text = "Tax could not be calculated. Reselect the customer to retry.";
                return;
            }

            var totals = CalculateSaleTotals();
            _detailsGrid.RefreshDataSource();
            _totalLabel.Text = totals.Tax > 0m
                ? $"Total: {totals.Total:C2} (Tax: {totals.Tax:C2})"
                : $"Total: {totals.Total:C2}";
            if (!_tenderAmountManuallyChanged)
            {
                _isUpdatingSettlementInput = true;
                _amountTenderedInput.Value = Math.Min(totals.Total, _amountTenderedInput.Maximum);
                _isUpdatingSettlementInput = false;
            }
            UpdateSettlementSummary(totals.Total);
        }

        private (decimal Subtotal, decimal Tax, decimal Total) CalculateSaleTotals()
        {
            bool appliesTax = _taxRateCustomerId.HasValue &&
                int.TryParse(_customerLookup.EditValue?.ToString(), out var currentCustomerId) &&
                currentCustomerId == _taxRateCustomerId.Value;
            decimal subtotal = 0m;
            decimal taxTotal = 0m;
            decimal total = 0m;

            foreach (var line in _lineItems)
            {
                decimal roundedUnitPrice = Math.Round(line.UnitPrice, 2, MidpointRounding.ToEven);
                decimal lineSubtotal = Math.Round(line.Quantity * roundedUnitPrice, 2, MidpointRounding.ToEven);
                decimal taxableAmount = line.Quantity * line.UnitPrice - line.DiscountAmount;
                decimal lineTax = appliesTax && taxableAmount > 0m
                    ? Math.Round(taxableAmount * _customerTaxRate, 2, MidpointRounding.ToEven)
                    : 0m;
                line.TaxAmount = lineTax;

                subtotal += lineSubtotal;
                taxTotal += lineTax;
                total += line.LineTotal;
            }

            return (subtotal, taxTotal, total);
        }

        private async Task RefreshCustomerTaxRateAsync()
        {
            int requestVersion = ++_taxRateRequestVersion;
            if (!int.TryParse(_customerLookup.EditValue?.ToString(), out var customerId) || customerId <= 0)
            {
                _taxRateCustomerId = null;
                _customerTaxRate = 0m;
                _customerTaxRateLookupFailed = false;
                _isLoadingCustomerTaxRate = false;
                _saveButton.Enabled = true;
                UpdateTotal();
                return;
            }

            _taxRateCustomerId = null;
            _customerTaxRate = 0m;
            _customerTaxRateLookupFailed = false;
            _isLoadingCustomerTaxRate = true;
            _saveButton.Enabled = false;
            UpdateTotal();

            try
            {
                decimal taxRate = await _taxRateService.GetTaxRateForCustomerAsync(customerId, CancellationToken);
                if (requestVersion == _taxRateRequestVersion && IsCurrentCustomer(customerId))
                {
                    _customerTaxRate = taxRate;
                    _taxRateCustomerId = customerId;
                }
            }
            catch (OperationCanceledException) when (CancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (requestVersion == _taxRateRequestVersion && IsCurrentCustomer(customerId))
                {
                    _customerTaxRateLookupFailed = true;
                    ShowError($"Unable to calculate tax for the selected customer: {ex.Message}");
                }
            }
            finally
            {
                if (requestVersion == _taxRateRequestVersion && !IsDisposed)
                {
                    _isLoadingCustomerTaxRate = false;
                    _saveButton.Enabled = true;
                    UpdateTotal();
                }
            }
        }

        private bool IsCurrentCustomer(int customerId)
        {
            return int.TryParse(_customerLookup.EditValue?.ToString(), out var currentCustomerId) &&
                currentCustomerId == customerId;
        }

        private void UpdateSettlementSummary(decimal? saleTotal = null)
        {
            if (_isLoadingCustomerTaxRate || _customerTaxRateLookupFailed)
            {
                return;
            }

            decimal total = saleTotal ?? CalculateSaleTotals().Total;
            decimal tendered = _amountTenderedInput.Value;
            string method = _paymentMethodBox.SelectedItem?.ToString() ?? "Cash";
            if (!method.Equals("Cash", StringComparison.OrdinalIgnoreCase) && tendered > total)
            {
                _settlementSummaryLabel.Text = "Non-cash payment cannot exceed the total.";
                return;
            }

            decimal amountPaid = Math.Min(tendered, total);
            decimal balanceDue = total - amountPaid;
            bool hasCustomer = int.TryParse(_customerLookup.EditValue?.ToString(), out var selectedCustomerId) && selectedCustomerId > 0;
            if (balanceDue > 0m && !hasCustomer)
            {
                _settlementSummaryLabel.Text = "Select a customer for any unpaid balance.";
                return;
            }
            decimal changeDue = method.Equals("Cash", StringComparison.OrdinalIgnoreCase)
                ? Math.Max(0m, tendered - amountPaid)
                : 0m;
            _settlementSummaryLabel.Text = $"Balance due: {balanceDue:C2}    Change: {changeDue:C2}";
        }

        private async Task SaveSaleAsync()
        {
            using var submissionLease = _saleSubmissionGate.TryEnter();
            if (submissionLease is null)
            {
                return;
            }

            if (_pendingSaleSubmission is null)
            {
                if (!_lineItems.Any())
                {
                    ShowInfo("Please add at least one product line.");
                    return;
                }

                int? customerId = int.TryParse(_customerLookup.EditValue?.ToString(), out var selectedCustomerId) && selectedCustomerId > 0
                    ? selectedCustomerId
                    : null;
                if (_isLoadingCustomerTaxRate)
                {
                    ShowInfo("Please wait while the customer tax rate is calculated.");
                    return;
                }
                if (customerId.HasValue && (_customerTaxRateLookupFailed || _taxRateCustomerId != customerId))
                {
                    ShowError("Customer tax could not be confirmed. Reselect the customer before saving this sale.");
                    return;
                }

                // Catch obvious stale-stock errors early; the service performs the authoritative atomic check.
                foreach (var line in _lineItems)
                {
                    if (line.Quantity > line.AvailableStock)
                    {
                        ShowError($"Insufficient stock for {line.ProductName}. Available: {line.AvailableStock}, Requested: {line.Quantity}");
                        return;
                    }
                }

                string paymentMethod = _paymentMethodBox.SelectedItem?.ToString() ?? "Cash";
                decimal amountTendered = _amountTenderedInput.Value;
                decimal saleTotal = CalculateSaleTotals().Total;
                if (!paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase) && amountTendered > saleTotal)
                {
                    ShowError("Non-cash payment cannot exceed the sale total.");
                    return;
                }
                if (saleTotal - Math.Min(amountTendered, saleTotal) > 0m && !customerId.HasValue)
                {
                    ShowError("Select a customer to save an unpaid balance. Walk-in sales must be paid in full.");
                    return;
                }

                var sale = new Sale
                {
                    CustomerId = customerId,
                    CustomerName = customerId.HasValue ? _customerLookup.Text : "Walk-in",
                    SaleDate = DateTime.UtcNow,
                    TotalAmount = saleTotal
                };

                var details = _lineItems.Select(line => new SaleDetail
                {
                    ProductId = line.ProductId,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    DiscountAmount = line.DiscountAmount,
                    TaxAmount = line.TaxAmount,
                    Product = new Product { Id = line.ProductId, Name = line.ProductName }
                }).ToList();

                _pendingSaleSubmission = new SaleSubmissionSnapshot(
                    sale,
                    details,
                    new SalePaymentRequest
                    {
                        AmountTendered = amountTendered,
                        Method = paymentMethod
                    });
            }

            SaleCreationResult saleCreation;
            decimal amountTenderedForReceipt = 0m;
            try
            {
                ShowProgress("Saving sale...");
                SetWaitCursor(true);
                _saveButton.Enabled = false;
                SetPendingSubmissionMode(isPending: true);
                var pendingSubmission = _pendingSaleSubmission
                    ?? throw new InvalidOperationException("The sale retry snapshot is missing.");
                var attempt = pendingSubmission.CreateAttempt();
                amountTenderedForReceipt = attempt.Payment.AmountTendered;
                saleCreation = _currentDraft is null
                    ? await _salesService.CreateSaleWithReceiptAsync(
                        attempt.Sale,
                        attempt.Details,
                        attempt.Payment,
                        CancellationToken)
                    : await _salesService.CreateSaleWithReceiptAsync(
                        _currentDraft.Id,
                        attempt.Sale,
                        attempt.Details,
                        attempt.Payment,
                        CancellationToken);
                _pendingSaleSubmission = null;
            }
            catch (Exception ex) when (ex is MMNextPOS.Domain.Models.ValidationException or InsufficientStockException)
            {
                _pendingSaleSubmission = null;
                ShowError($"Sale was not saved: {ex.Message}");
                return;
            }
            catch (Exception ex)
            {
                ShowError($"Sale save outcome is not confirmed. Restore the database connection, then choose Retry Save. The same request key and sale contents are retained. Details: {ex.Message}");
                return;
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _saveButton.Enabled = true;
                SetPendingSubmissionMode(_pendingSaleSubmission is not null);
            }

            var createdSale = saleCreation.Sale;
            _currentDraft = null;

            decimal amountPaid = Math.Min(amountTenderedForReceipt, createdSale.TotalAmount);
            decimal balanceDue = createdSale.TotalAmount - amountPaid;
            decimal changeDue = Math.Max(0m, amountTenderedForReceipt - amountPaid);
            ShowInfo($"Sale #{createdSale.Id} created. Paid: {amountPaid:C2}; due: {balanceDue:C2}; change: {changeDue:C2}.");
            try
            {
                ShowReceiptPreview(saleCreation.ReceiptText);
            }
            catch (Exception ex)
            {
                ShowError($"Sale #{createdSale.Id} was saved, but receipt preview could not be opened: {ex.Message}");
            }

            this.DialogResult = DialogResult.OK;
        }

        private void SetPendingSubmissionMode(bool isPending)
        {
            _customerLookup.Enabled = !isPending;
            _searchProductBox.Enabled = !isPending;
            _detailsGrid.Enabled = !isPending;
            _addLineButton.Enabled = !isPending;
            _removeLineButton.Enabled = !isPending;
            _amountTenderedInput.Enabled = !isPending;
            _paymentMethodBox.Enabled = !isPending;
            _holdButton.Enabled = !isPending;
            _printButton.Enabled = !isPending && _lineItems.Any();
            _cancelButton.Enabled = !isPending;
            _saveButton.Text = isPending ? "Retry Save" : "Save Sale";
            _saveButton.ToolTip = isPending
                ? "Retry the exact same sale request after restoring the database connection"
                : "Save the current sale";
        }

        private async Task HoldDraftAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line before holding.");
                return;
            }

            if (!int.TryParse(_customerLookup.EditValue?.ToString(), out var customerId) || customerId <= 0)
            {
                ShowInfo("Please select a customer before holding.");
                return;
            }

            if (_isLoadingCustomerTaxRate)
            {
                ShowInfo("Please wait while the customer tax rate is calculated.");
                return;
            }
            if (_customerTaxRateLookupFailed || _taxRateCustomerId != customerId)
            {
                ShowError("Customer tax could not be confirmed. Reselect the customer before holding this sale.");
                return;
            }

            try
            {
                ShowProgress("Holding draft...");
                SetWaitCursor(true);
                _holdButton.Enabled = false;

                var totals = CalculateSaleTotals();
                var details = _lineItems.Select(line => new SaleTempDetail
                {
                    ProductId = line.ProductId,
                    Quantity = line.Quantity,
                    UnitPrice = line.UnitPrice,
                    DiscountAmount = line.DiscountAmount,
                    TaxAmount = line.TaxAmount,
                    LineTotal = line.LineTotal
                }).ToList();

                var isNewDraft = _currentDraft == null;
                var draft = _currentDraft ?? new SaleTemp();
                draft.CustomerId = customerId;
                draft.CustomerName = _customerLookup.Text;
                draft.SaleDate = DateTime.UtcNow;
                draft.TotalAmount = totals.Subtotal;
                draft.DiscountAmount = _lineItems.Sum(line => line.DiscountAmount);
                draft.TaxAmount = totals.Tax;
                draft.NetAmount = totals.Total;
                draft.Status = "Draft";
                draft.Notes = string.IsNullOrWhiteSpace(draft.Notes) ? "Auto-saved draft" : draft.Notes;

                _currentDraft = await _saleTempService.SaveDraftWithDetailsAsync(draft, details, CancellationToken);
                _isResumingDraft = true;
                _printButton.Enabled = _lineItems.Any();
                ShowInfo(isNewDraft ? "Draft saved successfully." : "Draft updated successfully.");
            }
            catch (Exception ex)
            {
                ShowError($"Failed to hold draft: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _holdButton.Enabled = true;
            }
        }

        private Task PrintReceiptAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Add at least one item to preview a draft receipt.");
                return Task.CompletedTask;
            }

            try
            {
                ShowProgress("Preparing draft receipt preview...");
                SetWaitCursor(true);
                _printButton.Enabled = false;
                ShowReceiptPreview(GenerateReceiptText());
            }
            catch (Exception ex)
            {
                ShowError($"Failed to preview draft receipt: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _printButton.Enabled = _lineItems.Any();
            }

            return Task.CompletedTask;
        }

        private void ShowReceiptPreview(string receiptText)
        {
            using var report = new SaleReceiptPreviewReport(receiptText, _translationService);
            using var printTool = new ReportPrintTool(report);
            printTool.ShowPreviewDialog();
        }

        private string GenerateReceiptText()
        {
            var draftNumber = _currentDraft?.Id.ToString() ?? "Not saved";
            var customerName = string.IsNullOrWhiteSpace(_customerLookup.Text)
                ? "Walk-in"
                : _customerLookup.Text;
            var lines = new List<string>
            {
                "MMNext POS - DRAFT RECEIPT",
                "NOT A COMPLETED SALE",
                "====================",
                $"Draft #: {draftNumber}",
                $"Date: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"Customer: {customerName}",
                "----------------------------"
            };

            foreach (var line in _lineItems)
            {
                lines.Add($"{line.ProductName} x{line.Quantity} @ {line.UnitPrice:C2} = {line.LineTotal:C2}");
            }

            lines.Add("----------------------------");
            lines.Add($"Total: {_lineItems.Sum(l => l.LineTotal):C2}");
            lines.Add("====================");
            lines.Add("Thank you for your purchase!");

            return string.Join(Environment.NewLine, lines);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
                return true;
            }
            if (keyData == (Keys.Control | Keys.S))
            {
                _ = SaveSaleAsync();
                return true;
            }
            if (keyData == Keys.F2)
            {
                _ = HoldDraftAsync();
                return true;
            }
            if (keyData == Keys.Enter && _searchProductBox.Focused)
            {
                _ = AddProductLineAsync();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        #region ViewModel

        private class SaleDetailViewModel
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
            public decimal DiscountAmount { get; set; }
            public decimal TaxAmount { get; set; }
            public int AvailableStock { get; set; }
            public decimal LineTotal => Math.Round(
                Quantity * Math.Round(UnitPrice, 2, MidpointRounding.ToEven)
                    - Math.Round(DiscountAmount, 2, MidpointRounding.ToEven)
                    + Math.Round(TaxAmount, 2, MidpointRounding.ToEven),
                2,
                MidpointRounding.ToEven);
        }

        #endregion
    }
}
