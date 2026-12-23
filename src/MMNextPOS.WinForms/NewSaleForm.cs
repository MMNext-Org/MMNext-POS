using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Dialog for creating a new sale with line items, with SaleTemp integration for live draft/hold/resume.
    /// </summary>
    public class NewSaleForm : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly ISaleTempService _saleTempService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly ICompanyService _companyService;
        private readonly ITranslationService _translationService;
        private readonly IReceiptPrintRouter? _printRouter;

        // UI Controls
        private NativeLookUpEdit _customerLookup = null!;
        private DataGridView _detailsGrid = null!;
        private NativeButton _addLineButton = null!;
        private NativeButton _removeLineButton = null!;
        private NativeButton _saveButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeButton _holdButton = null!;
        private NativeButton _printButton = null!;
        private NativeLabel _totalLabel = null!;
        private NativeSpinEdit _tenderedEdit = null!;
        private NativeComboBoxEdit _paymentMethodCombo = null!;
        private NativeLabel _changeDueLabel = null!;
        private int _lastCompletedSaleId = 0;
        private NativeLookUpEdit _productLookup = null!;
        private NativeProgressBar _progressBar = null!;
        private BindingList<SaleDetailViewModel> _lineItems = new();

        // Cache for products (for lookup)
        private List<Product> _allProducts = new();

        // Debounce timer for in-memory product search filter
        private System.Windows.Forms.Timer _searchDebounceTimer = null!;
        private string _lastSearchText = string.Empty;
        private string _searchMethod = "Contains";
        // Suppresses ApplyInMemoryProductFilter while we programmatically clear the editor.
        private bool _suppressSearch;

        // SaleTemp integration
        private SaleTemp? _currentDraft = null;
        private bool _isResumingDraft = false;

        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            IProductService productService,
            ICustomerService customerService,
            ICompanyService companyService,
            ITranslationService translationService,
            IReceiptPrintRouter? printRouter = null)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _companyService = companyService ?? throw new ArgumentNullException(nameof(companyService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
            _printRouter = printRouter;

            InitializeComponent();
            this.Load += async (s, e) => await LoadReferenceDataAsync();

            // Debounce timer for in-memory product search filter (~250ms)
            _searchDebounceTimer = new System.Windows.Forms.Timer { Interval = 250 };
            _searchDebounceTimer.Tick += (s, e) =>
            {
                _searchDebounceTimer.Stop();
                ApplyInMemoryProductFilter();
            };
        }

        // Overload for resuming a draft
        public NewSaleForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            IProductService productService,
            ICustomerService customerService,
            ICompanyService companyService,
            ITranslationService translationService,
            SaleTemp draft) : this(salesService, saleTempService, productService, customerService, companyService, translationService)
        {
            _currentDraft = draft ?? throw new ArgumentNullException(nameof(draft));
            _isResumingDraft = true;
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
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 7,
                Padding = new Padding(16, 14, 16, 10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));   // Header
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // Grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));   // Line buttons (Add/Remove)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));   // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));   // Payment
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));   // Buttons
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // Progress bar

            // Header panel (Customer + Product search)
            var headerPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8)
            };

            var customerLabel = new NativeLabel
            {
                Text = "Customer:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(16, 18),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(80, 25)
            };

            _customerLookup = new NativeLookUpEdit
            {
                Location = new Point(100, 12),
                Width = 300,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    SearchMode = NativeSearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0
                }
            };
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Name"));
            _customerLookup.ToolTip = "Select a customer for this sale";
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Phone", "Phone"));

            var productSearchLabel = new NativeLabel
            {
                Text = "Product:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(426, 18),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(80, 25)
            };

            _productLookup = new NativeLookUpEdit
            {
                Location = new Point(500, 12),
                Width = 300,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Type product name or SKU...",
                    SearchMode = NativeSearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0,
                    ImmediatePopup = false
                }
            };
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Product"));
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Sku", "SKU"));
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Barcode", "Barcode"));
            _productLookup.TextChanged += (s, e) =>
            {
                if (_suppressSearch) return;
                // Debounced in-memory filter on text change
                RestartSearchDebounce();
            };
            BrandTheme.StyleInput(_customerLookup);
            BrandTheme.StyleInput(_productLookup);
            headerPanel.Controls.Add(customerLabel);
            headerPanel.Controls.Add(_customerLookup);
            headerPanel.Controls.Add(productSearchLabel);
            headerPanel.Controls.Add(_productLookup);

            // Details Grid (native DataGridView; Qty/Unit Price editable,
            // everything else read-only, as with the old spin editors)
            _detailsGrid = NativeGridHelper.CreateEditableGrid();
            _detailsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 250),
                NativeGridHelper.TextColumn("Sku", "SKU", 100),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("Quantity", "Qty", 70)),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("UnitPrice", "Unit Price", 100, "c2")),
                NativeGridHelper.TextColumn("LineTotal", "Line Total", 120, "c2"),
                NativeGridHelper.TextColumn("AvailableStock", "Stock", 70)
            });
            _detailsGrid.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.DataSource = _lineItems;

            // Buttons for adding/removing lines (placed in mainLayout row 2)
            var lineButtonsPanel = new Panel
            {
                Dock = DockStyle.Fill
            };

            _addLineButton = new NativeButton
            {
                Text = "Add Product",
                Location = new Point(10, 10),
                Width = 120,
                Height = 30
            };
            BrandTheme.StyleSecondaryButton(_addLineButton);
            _addLineButton.ToolTip = "Add a product line to the sale";
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _removeLineButton = new NativeButton
            {
                Text = "Remove Line",
                Location = new Point(140, 10),
                Width = 120,
                Height = 30
            };
            BrandTheme.StyleGhostButton(_removeLineButton);
            _removeLineButton.ToolTip = "Remove the selected product line";
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();

            lineButtonsPanel.Controls.Add(_addLineButton);
            lineButtonsPanel.Controls.Add(_removeLineButton);

            // Total label panel
            var totalPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4),
                Padding = new Padding(16, 6, 16, 6)
            };

            _totalLabel = new NativeLabel
            {
                Text = "Total: 0.00",
                Appearance = { Font = new Font("Segoe UI", 20, FontStyle.Bold), ForeColor = BrandTheme.Primary },
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                AutoSizeMode = NativeLabelAutoSizeMode.None
            };
            totalPanel.Controls.Add(_totalLabel);

            // Payment panel
            var paymentPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 4, 0, 4)
            };
            var tenderedLabel = new NativeLabel
            {
                Text = "Tendered:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(10, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(70, 22)
            };
            _tenderedEdit = new NativeSpinEdit
            {
                Location = new Point(85, 8),
                Width = 120,
                Height = 30,
                Properties = { MinValue = 0, MaxValue = 999999, Increment = 0.01m }
            };
            var methodLabel = new NativeLabel
            {
                Text = "Method:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(215, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(55, 22)
            };
            _paymentMethodCombo = new NativeComboBoxEdit
            {
                Location = new Point(275, 8),
                Width = 130,
                Height = 30,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _paymentMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "Bank Transfer", "QR", "Credit" });
            _paymentMethodCombo.SelectedIndex = 0;
            var changeLabel = new NativeLabel
            {
                Text = "Change due:",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                Location = new Point(415, 12),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(75, 22)
            };
            _changeDueLabel = new NativeLabel
            {
                Text = "0.00",
                Location = new Point(495, 8),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(100, 22),
                Appearance = { Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = BrandTheme.Primary },
                BackColor = BrandTheme.Surface
            };
            _tenderedEdit.EditValueChanged += (s, e) => UpdateChangeDue();
            _paymentMethodCombo.SelectedIndexChanged += (s, e) => UpdateChangeDue();

            BrandTheme.StyleInput(_tenderedEdit);
            BrandTheme.StyleInput(_paymentMethodCombo);
            paymentPanel.Controls.Add(tenderedLabel);
            paymentPanel.Controls.Add(_tenderedEdit);
            paymentPanel.Controls.Add(methodLabel);
            paymentPanel.Controls.Add(_paymentMethodCombo);
            paymentPanel.Controls.Add(changeLabel);
            paymentPanel.Controls.Add(_changeDueLabel);

            // Bottom buttons
            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _saveButton = new NativeButton
            {
                Text = "Save Sale",
                Location = new Point(10, 15),
                Width = 120,
                Height = 35
            };
            _saveButton.Font = new Font("Segoe UI", 11, FontStyle.Bold);
            BrandTheme.StylePrimaryButton(_saveButton);
            _saveButton.ToolTip = "Save the current sale";
            _saveButton.Click += async (s, e) => await SaveSaleAsync();

            _holdButton = new NativeButton
            {
                Text = "Hold Draft",
                Location = new Point(140, 15),
                Width = 100,
                Height = 35
            };
            BrandTheme.StyleSecondaryButton(_holdButton);
            _holdButton.ToolTip = "Hold the current draft for later resumption";
            _holdButton.Click += async (s, e) => await HoldDraftAsync();

            _printButton = new NativeButton
            {
                Text = "Print Receipt",
                Location = new Point(250, 15),
                Width = 100,
                Height = 35,
                Enabled = false
            };
            BrandTheme.StyleSecondaryButton(_printButton);
            _printButton.ToolTip = "Print a receipt for the current sale";
            _printButton.Click += async (s, e) => await PrintReceiptAsync();

            _cancelButton = new NativeButton
            {
                Text = "Cancel",
                Location = new Point(360, 15),
                Width = 100,
                Height = 35
            };
            BrandTheme.StyleGhostButton(_cancelButton);
            _cancelButton.ToolTip = "Cancel the current sale and close the form";
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_saveButton);
            buttonPanel.Controls.Add(_holdButton);
            buttonPanel.Controls.Add(_printButton);
            buttonPanel.Controls.Add(_cancelButton);

            // Progress indicator - placed in its own row in mainLayout
            _progressBar = new NativeProgressBar
            {
                Dock = DockStyle.Bottom,
                Height = 18,
                ForeColor = BrandTheme.Primary,
                BackColor = BrandTheme.CreamAlt
            };

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(lineButtonsPanel, 0, 2);
            mainLayout.Controls.Add(totalPanel, 0, 3);
            mainLayout.Controls.Add(paymentPanel, 0, 4);
            mainLayout.Controls.Add(buttonPanel, 0, 5);
            mainLayout.Controls.Add(_progressBar, 0, 6);

            this.Controls.Add(mainLayout);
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

                // Load products for lookup (active only, so memory filter matches DB search)
                _allProducts = (await _productService.GetAllAsync(CancellationToken))
                    .Where(p => p.IsActive)
                    .ToList();
                BindProductLookup();

                // Load company search method preference
                var company = await _companyService.GetAllAsync(CancellationToken);
                var activeCompany = company.FirstOrDefault(c => c.IsActive);
                _searchMethod = activeCompany?.SearchMethod ?? "Contains";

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

        private Task LoadDraftAsync()
        {
            if (_currentDraft == null) return Task.CompletedTask;

            try
            {
                ShowProgress("Loading draft...");
                SetWaitCursor(true);

                // Load customer
                if (_currentDraft.CustomerId.HasValue)
                {
                    _customerLookup.EditValue = _currentDraft.CustomerId.Value;
                }

                // Load sale temp details (would need a detail service - for now we'll simulate)
                // In a real implementation, you'd load from SaleTempDetail table
                // For now, we'll just set the basic info

                _totalLabel.Text = $"Total: {_currentDraft.NetAmount:C2}";
                _printButton.Enabled = true;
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
            return Task.CompletedTask;
        }

        private void RestartSearchDebounce()
        {
            _searchDebounceTimer.Stop();
            _searchDebounceTimer.Start();
        }

        private void ApplyInMemoryProductFilter()
        {
            var text = _productLookup.Text?.Trim() ?? string.Empty;
            if (text == _lastSearchText) return;
            _lastSearchText = text;

            if (string.IsNullOrWhiteSpace(text))
            {
                // Reset to full list
                _productLookup.Properties.DataSource = _allProducts;
                return;
            }

            var useStartsWith = string.Equals(_searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);

            var matches = _allProducts.Where(p =>
            {
                var name = p.Name ?? string.Empty;
                var sku = p.Sku ?? string.Empty;
                var barcode = p.Barcode ?? string.Empty;

                if (useStartsWith)
                {
                    return name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                           sku.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                           barcode.StartsWith(text, StringComparison.OrdinalIgnoreCase);
                }
                return name.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                       sku.Contains(text, StringComparison.OrdinalIgnoreCase) ||
                       barcode.Contains(text, StringComparison.OrdinalIgnoreCase);
            }).ToList();

            _productLookup.Properties.DataSource = matches;
        }

        private async Task AddProductLineAsync()
        {
            var searchText = _productLookup.Text?.Trim();
            if (string.IsNullOrEmpty(searchText))
            {
                ShowInfo("Please enter a product name or SKU to search.");
                return;
            }

            // First try exact barcode match (Enter with barcode input)
            var barcodeMatch = await _productService.GetByBarcodeAsync(searchText, CancellationToken);
            if (barcodeMatch != null)
            {
                AddProductToLine(barcodeMatch);
                ClearProductLookup();
                return;
            }

            // Fall back to in-memory filtered search
            var useStartsWith = string.Equals(_searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);
            var matches = _allProducts.Where(p =>
            {
                var name = p.Name ?? string.Empty;
                var sku = p.Sku ?? string.Empty;
                var barcode = p.Barcode ?? string.Empty;

                if (useStartsWith)
                {
                    return name.StartsWith(searchText, StringComparison.OrdinalIgnoreCase) ||
                           sku.StartsWith(searchText, StringComparison.OrdinalIgnoreCase) ||
                           barcode.StartsWith(searchText, StringComparison.OrdinalIgnoreCase);
                }
                return name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                       sku.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                       barcode.Contains(searchText, StringComparison.OrdinalIgnoreCase);
            }).ToList();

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

            AddProductToLine(selectedProduct);
            ClearProductLookup();
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
        }

        /// <summary>
        /// Clears the product lookup editor without triggering the debounced in-memory filter.
        /// </summary>
        private void ClearProductLookup()
        {
            _searchDebounceTimer.Stop();
            _suppressSearch = true;
            _productLookup.EditValue = null;
            _productLookup.Text = string.Empty;
            _suppressSearch = false;
            _lastSearchText = string.Empty;
            _productLookup.Properties.DataSource = _allProducts;
        }

        private void AddProductToLine(Product product)
        {
            // Check if already in lines
            var existing = _lineItems.FirstOrDefault(l => l.ProductId == product.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _detailsGrid.Refresh();
                UpdateTotal();
                return;
            }

            // Add new line
            var line = new SaleDetailViewModel
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Sku = product.Sku,
                Quantity = 1,
                UnitPrice = product.Price,
                AvailableStock = product.StockQuantity
            };

            _lineItems.Add(line);
            _productLookup.EditValue = null;
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
        }

        private void RemoveSelectedLine()
        {
            if (_detailsGrid.CurrentRow?.DataBoundItem is SaleDetailViewModel line)
            {
                _lineItems.Remove(line);
                UpdateTotal();
            }
        }

        private void DetailsView_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var fieldName = _detailsGrid.Columns[e.ColumnIndex].DataPropertyName;
            if (_detailsGrid.Rows[e.RowIndex].DataBoundItem is not SaleDetailViewModel line) return;

            if (fieldName == "Quantity")
            {
                // Spin-editor range was 1..9999; clamp, then clamp to stock.
                if (line.Quantity < 1) line.Quantity = 1;
                if (line.Quantity > 9999) line.Quantity = 9999;
                if (line.Quantity > line.AvailableStock)
                {
                    line.Quantity = Math.Max(1, line.AvailableStock);
                    ShowInfo($"Insufficient stock. Available: {line.AvailableStock}");
                }
                _detailsGrid.InvalidateRow(e.RowIndex);
                UpdateTotal();
            }
            else if (fieldName == "UnitPrice")
            {
                if (line.UnitPrice < 0) line.UnitPrice = 0;
                if (line.UnitPrice > 999999) line.UnitPrice = 999999;
                // LineTotal is computed from Quantity * UnitPrice; just refresh row + total.
                _detailsGrid.InvalidateRow(e.RowIndex);
                UpdateTotal();
            }
        }

        private void UpdateTotal()
        {
            decimal total = _lineItems.Sum(l => l.LineTotal);
            _totalLabel.Text = $"Total: {total:C2}";
            UpdateChangeDue();
        }

        private void UpdateChangeDue()
        {
            if (_tenderedEdit == null || _changeDueLabel == null) return;
            var total = _lineItems.Sum(l => l.LineTotal);
            var tendered = (decimal)_tenderedEdit.Value;
            var change = Math.Max(0m, tendered - total);
            _changeDueLabel.Text = change.ToString("C2");
            _changeDueLabel.Appearance.ForeColor =
                tendered > 0m && tendered < total ? BrandTheme.Danger : BrandTheme.Primary;
        }

        private async Task SaveSaleAsync()
        {
            // Validate
            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer.");
                return;
            }

            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line.");
                return;
            }

            // Check stock for all lines
            foreach (var line in _lineItems)
            {
                if (line.Quantity > line.AvailableStock)
                {
                    ShowError($"Insufficient stock for {line.ProductName}. Available: {line.AvailableStock}, Requested: {line.Quantity}");
                    return;
                }
            }

            try
            {
                ShowProgress("Saving sale...");
                SetWaitCursor(true);
                _saveButton.Enabled = false;
                _holdButton.Enabled = false;
                _printButton.Enabled = false;
                _cancelButton.Enabled = false;

                var customerId = Convert.ToInt32(_customerLookup.EditValue);

                // Build sale
                var sale = new Sale
                {
                    CustomerId = customerId,
                    SaleDate = DateTime.UtcNow,
                    TotalAmount = _lineItems.Sum(l => l.LineTotal)
                };

                var details = _lineItems.Select(l => new SaleDetail
                {
                    ProductId = l.ProductId,
                    Quantity = l.Quantity,
                    UnitPrice = l.UnitPrice
                }).ToList();

                // Build payment instruction from the payment panel.
                var netAmount = _lineItems.Sum(l => l.LineTotal);
                var tendered = (decimal)_tenderedEdit.Value;
                var payment = new SalePaymentRequest
                {
                    AmountTendered = tendered,
                    Method = _paymentMethodCombo.Text,
                    ReferenceNo = null,
                    Notes = null
                };

                // Create sale via service
                var createdSale = await _salesService.CreateSaleAsync(sale, details, payment, CancellationToken);
                _lastCompletedSaleId = createdSale.Id;

                // If we had a draft, delete it
                if (_currentDraft != null)
                {
                    await _saleTempService.DeleteAsync(_currentDraft.Id, CancellationToken);
                    _currentDraft = null;
                }

                ShowInfo($"Sale #{createdSale.Id} created successfully!\n" +
                         $"Paid: {createdSale.PaidAmount:C2} | Change: {createdSale.ChangeAmount:C2} | " +
                         $"Outstanding: {createdSale.NetAmount - createdSale.PaidAmount:C2}");
                _printButton.Enabled = true;
                this.DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save sale: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _saveButton.Enabled = true;
                _holdButton.Enabled = true;
                _cancelButton.Enabled = true;
            }
        }

        private async Task HoldDraftAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line before holding.");
                return;
            }

            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer before holding.");
                return;
            }

            try
            {
                ShowProgress("Holding draft...");
                SetWaitCursor(true);
                _holdButton.Enabled = false;

                var draft = _currentDraft ?? new SaleTemp();
                draft.CustomerId = Convert.ToInt32(_customerLookup.EditValue);
                draft.CustomerName = _customerLookup.Text;
                draft.SaleDate = DateTime.UtcNow;

                // Convert UI view models to domain SaleDetail objects
                var saleDetails = _lineItems.Select(lv => new SaleDetail
                {
                    ProductId = lv.ProductId,
                    Quantity = lv.Quantity,
                    UnitPrice = lv.UnitPrice,
                    DiscountAmount = 0m,
                    TaxAmount = 0m,
                    Id = 0,
                    SaleId = 0
                }).ToList();

                // Aggregate duplicate lines and round calculations
                await _salesService.AggregateDuplicateLines(saleDetails);
                await _salesService.RoundLines(saleDetails);

                // Compute totals
                decimal totalDiscount = saleDetails.Sum(d => d.DiscountAmount);
                decimal totalTax = saleDetails.Sum(d => d.TaxAmount);
                decimal totalLineTotal = saleDetails.Sum(d => d.LineTotal);
                decimal netAmount = totalLineTotal - totalDiscount - totalTax;

                // Set totals in draft
                draft.TotalAmount = totalLineTotal;
                draft.DiscountAmount = totalDiscount;
                draft.TaxAmount = totalTax;
                draft.NetAmount = netAmount;
                draft.Status = "Draft";
                draft.Notes = "Auto-saved draft";

                if (_currentDraft != null)
                {
                    // Update existing draft
                    draft.Id = _currentDraft.Id;
                    await _saleTempService.UpdateAsync(draft, CancellationToken);
                    ShowInfo("Draft updated successfully.");
                }
                else
                {
                    // Create new draft
                    var createdDraft = await _saleTempService.AddAsync(draft, CancellationToken);
                    _currentDraft = createdDraft;
                    _isResumingDraft = true;
                    ShowInfo("Draft saved successfully.");
                }

                _printButton.Enabled = true;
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

        /// <summary>
        /// Routes the completed sale to the configured thermal printer.
        /// Returns true when printed; false means "use the PDF fallback"
        /// (no printer configured, or sending failed and was reported).
        /// </summary>
        private async Task<bool> TryPrintThermalReceiptAsync(int saleId)
        {
            try
            {
                var sale = await _salesService.GetByIdAsync(saleId, CancellationToken);
                if (sale == null)
                    return false;
                var details = await _salesService.GetSaleDetailsAsync(saleId, CancellationToken);
                var companies = await _companyService.GetAllAsync(CancellationToken);
                var company = companies.FirstOrDefault(co => co.IsActive) ?? companies.FirstOrDefault();

                var items = new List<ReceiptLineItem>();
                foreach (var detail in details)
                {
                    var product = _allProducts.FirstOrDefault(pr => pr.Id == detail.ProductId)
                        ?? await _productService.GetByIdAsync(detail.ProductId, CancellationToken);
                    items.Add(new ReceiptLineItem(
                        product?.Name ?? $"Product #{detail.ProductId}",
                        detail.Quantity,
                        detail.UnitPrice,
                        detail.LineTotal));
                }

                var document = new ReceiptDocument
                {
                    ShopName = company?.Name ?? "MMNext POS",
                    ShopAddress = company?.Address,
                    ShopPhone = company?.Phone,
                    Title = "Receipt",
                    InvoiceNo = sale.InvoiceNo ?? sale.Id.ToString(),
                    IssuedAt = sale.SaleDate.ToLocalTime(),
                    CustomerName = sale.CustomerName ?? _customerLookup.Text,
                    Items = items,
                    SubTotal = sale.SubTotal,
                    DiscountAmount = sale.DiscountAmount,
                    TaxAmount = sale.TaxAmount,
                    TotalAmount = sale.TotalAmount,
                    PaidAmount = sale.PaidAmount,
                    ChangeAmount = sale.ChangeAmount,
                    PaymentMethod = sale.PaymentMethod
                };

                var isCash = string.Equals(
                    sale.PaymentMethod, "Cash", StringComparison.OrdinalIgnoreCase);
                var result = await _printRouter!.PrintReceiptAsync(
                    document, "Receipt", openCashDrawer: isCash ? null : false,
                    CancellationToken).ConfigureAwait(true);

                if (result.Sent)
                {
                    ShowInfo($"Receipt printed to {result.PrinterName}.");
                    return true;
                }
                if (result.Status == PrintRouteStatus.Failed)
                    ShowError($"Thermal print failed: {result.Error}\nSaving PDF receipt instead.");
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                ShowError($"Thermal print failed: {ex.Message}\nSaving PDF receipt instead.");
                return false;
            }
        }

        private async Task PrintReceiptAsync()
        {
            int saleIdToPrint = 0;

            // Priority 1: Use the last completed sale ID if available
            if (_lastCompletedSaleId > 0)
            {
                saleIdToPrint = _lastCompletedSaleId;
            }
            // Priority 2: Use the current draft if exists
            else if (_currentDraft != null)
            {
                saleIdToPrint = _currentDraft.Id;
            }
            // Priority 3: If there are line items but no draft/saved sale, create a temporary draft for printing
            else if (_lineItems.Any())
            {
                if (_customerLookup.EditValue == null)
                {
                    ShowInfo("Please select a customer before printing.");
                    return;
                }

                var draft = new SaleTemp
                {
                    CustomerId = Convert.ToInt32(_customerLookup.EditValue),
                    CustomerName = _customerLookup.Text,
                    SaleDate = DateTime.UtcNow,
                    TotalAmount = _lineItems.Sum(l => l.LineTotal),
                    NetAmount = _lineItems.Sum(l => l.LineTotal),
                    Status = "Print"
                };
                _currentDraft = await _saleTempService.AddAsync(draft, CancellationToken);
                saleIdToPrint = _currentDraft.Id;
            }

            if (saleIdToPrint == 0)
            {
                ShowInfo("No sale to print.");
                return;
            }

            try
            {
                ShowProgress("Printing receipt...");
                SetWaitCursor(true);
                _printButton.Enabled = false;

                // Thermal routing first: when a Receipt printer is
                // configured, print ESC/POS (with cash-drawer kick for
                // cash sales) and skip the PDF. No printer configured
                // or a send failure falls back to the PDF receipt below.
                if (_printRouter != null && _lastCompletedSaleId > 0 &&
                    await TryPrintThermalReceiptAsync(saleIdToPrint).ConfigureAwait(true))
                {
                    return;
                }

                // Generate receipt PDF using report service with Myanmar Unicode support
                var report = new SaleReceiptReport(_salesService, _productService, _customerService, _translationService);
                await report.PopulateAsync(saleIdToPrint, CancellationToken);
                using var stream = new MemoryStream();
                report.ExportToPdf(stream);
                var receiptBytes = stream.ToArray();

                // Show SaveFileDialog to choose save location
                using var saveDialog = new SaveFileDialog
                {
                    Filter = "PDF Files (*.pdf)|*.pdf",
                    FileName = $"Receipt_Sale{saleIdToPrint}.pdf",
                    Title = "Save Receipt PDF"
                };

                if (saveDialog.ShowDialog(this) != DialogResult.OK)
                {
                    // User cancelled
                    return;
                }

                string pdfPath = saveDialog.FileName;
                try
                {
                    await File.WriteAllBytesAsync(pdfPath, receiptBytes, CancellationToken);
                }
                catch (Exception ex)
                {
                    ShowError($"Failed to save receipt: {ex.Message}");
                    return;
                }

                // Show success message
                var receiptText = GenerateReceiptText();
                var message = receiptText + Environment.NewLine + Environment.NewLine +
                              $"PDF saved to: {pdfPath}";
                MessageBox.Show(this, message, $"Receipt - Sale #{saleIdToPrint}", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to print receipt: {ex.Message}");
            }
            finally
            {
                HideProgress();
                SetWaitCursor(false);
                _printButton.Enabled = true;
            }
        }

        private string GenerateReceiptText()
        {
            var lines = new List<string>
            {
                "MMNext POS - Receipt",
                "====================",
                $"Sale #: {_currentDraft?.Id ?? 0}",
                $"Date: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"Customer: {_currentDraft?.CustomerName ?? "Walk-in"}",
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
            if (keyData == Keys.F3)
            {
                _ = SearchAllProductsAsync();
                return true;
            }
            if (keyData == Keys.Enter && _productLookup.Focused)
            {
                _ = AddProductLineAsync();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private async Task SearchAllProductsAsync()
        {
            var keyword = _productLookup.Text?.Trim();
            try
            {
                SetWaitCursor(true);
                var results = await _productService.SearchAsync(keyword ?? string.Empty, 0, 50, _searchMethod, CancellationToken);
                if (!results.Any())
                {
                    ShowInfo("No products found.");
                    return;
                }

                if (results.Count == 1)
                {
                    AddProductToLine(results[0]);
                    _productLookup.EditValue = null;
                }
                else
                {
                    using var selector = new ProductSelectorForm(results);
                    if (selector.ShowDialog(this) == DialogResult.OK && selector.SelectedProduct != null)
                    {
                        AddProductToLine(selector.SelectedProduct);
                        _productLookup.EditValue = null;
                    }
                }
            }
            catch (Exception ex)
            {
                ShowError($"Search failed: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private void BindProductLookup()
        {
            _productLookup.Properties.DataSource = _allProducts;
            _productLookup.EditValue = null;
        }

        #region ViewModel

        private class SaleDetailViewModel
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int Quantity { get; set; }
            public decimal UnitPrice { get; set; }
            public int AvailableStock { get; set; }
            public decimal LineTotal => Quantity * UnitPrice;
        }

        #endregion
    }
}
