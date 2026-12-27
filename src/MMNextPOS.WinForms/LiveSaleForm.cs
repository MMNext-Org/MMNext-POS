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
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Read-only display form for active/live sale drafts.
    /// Shows the current sale details without allowing edits.
    /// </summary>
    public class LiveSaleForm : AsyncFormBase
    {
        private readonly ISaleTempService _saleTempService;
        private readonly ISalesService _salesService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;
        private readonly IPaymentService _paymentService;
        private readonly IInvoiceService _invoiceService;
        private readonly ITranslationService _translationService;
        private readonly ICompanyService _companyService;

        // UI Controls
        private NativeLookUpEdit _customerLookup = null!;
        private DataGridView _detailsGrid = null!;
        private NativeLabel _totalLabel = null!;
        private BindingList<SaleDetailViewModel> _lineItems = new();
        private NativeComboBoxEdit _paymentMethodCombo = null!;
        private NativeButton _printButton = null!;
        private NativeLookUpEdit _productLookup = null!;
        private NativeProgressBar _progressBar = null!;

        // Cache for products
        private List<Product> _allProducts = new();

        // Debounce timer for in-memory product search filter
        private System.Windows.Forms.Timer _searchDebounceTimer = null!;
        private string _lastSearchText = string.Empty;
        private string _searchMethod = "Contains";
        // Suppresses ApplyInMemoryProductFilter while we programmatically clear the editor.
        private bool _suppressSearch;

        // Current draft being displayed
        private SaleTemp? _currentDraft = null;

        public LiveSaleForm(
            ISaleTempService saleTempService,
            ISalesService salesService,
            IProductService productService,
            ICustomerService customerService,
            IPaymentService paymentService,
            IInvoiceService invoiceService,
            ITranslationService translationService,
            ICompanyService companyService)
        {
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _invoiceService = invoiceService ?? throw new ArgumentNullException(nameof(invoiceService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
            _companyService = companyService ?? throw new ArgumentNullException(nameof(companyService));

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

        private void InitializeComponent()
        {
            this.Text = "Live Sale";
            this.Size = new Size(1280, 820);
            this.MinimumSize = new Size(1024, 680);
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
                RowCount = 5,
                Padding = new Padding(16, 14, 16, 10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));  // Header
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));  // Progress
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Buttons

            // Header panel (Customer + Payment method + Product search)
            var headerPanel = new CardPanel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 0, 8),
                Padding = new Padding(10, 6, 10, 6)
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 2,
                Padding = new Padding(5)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));   // Customer label
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));    // Customer lookup
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));   // Payment label
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 200));  // Payment combo
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));         // Row 0
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));         // Row 1

            var customerLabel = new NativeLabel
            {
                Text = "Customer:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near } }
            };
            _customerLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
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
            _customerLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Phone", "Phone"));

            var paymentLabel = new NativeLabel
            {
                Text = "Payment:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near } }
            };
            _paymentMethodCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
            };
            _paymentMethodCombo.Properties.Items.AddRange(new[] { "Cash", "Card", "Store Credit", "Gift Card" });
            _paymentMethodCombo.Text = "Cash";

            var productLabel = new NativeLabel
            {
                Text = "Product:",
                Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold),
                ForeColor = BrandTheme.Text,
                BackColor = BrandTheme.Surface,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near } }
            };
            _productLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Type product...",
                    SearchMode = NativeSearchMode.AutoFilter,
                    AutoSearchColumnIndex = 0
                }
            };
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Product"));
            _productLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Sku", "SKU"));
            _productLookup.TextChanged += (s, e) =>
            {
                if (_suppressSearch) return;
                RestartSearchDebounce();
            };

            BrandTheme.StyleInput(_customerLookup);
            BrandTheme.StyleInput(_paymentMethodCombo);
            BrandTheme.StyleInput(_productLookup);
            headerLayout.Controls.Add(customerLabel, 0, 0);
            headerLayout.Controls.Add(_customerLookup, 1, 0);
            headerLayout.Controls.Add(paymentLabel, 2, 0);
            headerLayout.Controls.Add(_paymentMethodCombo, 3, 0);
            headerLayout.Controls.Add(productLabel, 0, 1);
            headerLayout.Controls.Add(_productLookup, 1, 1);
            headerLayout.SetColumnSpan(_productLookup, 3);

            headerPanel.Controls.Add(headerLayout);

            // Details Grid (native DataGridView; Qty/Unit Price editable,
            // everything else read-only, as with the old spin editors)
            _detailsGrid = NativeGridHelper.CreateListGrid();
            _detailsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 250),
                NativeGridHelper.TextColumn("Sku", "SKU", 100),
                NativeGridHelper.TextColumn("Quantity", "Qty", 70),
                NativeGridHelper.TextColumn("UnitPrice", "Unit Price", 100, "c2"),
                NativeGridHelper.TextColumn("LineTotal", "Line Total", 120, "c2"),
                NativeGridHelper.TextColumn("AvailableStock", "Stock", 70)
            });
            _detailsGrid.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.DataSource = _lineItems;

            // Progress bar row
            _progressBar = new NativeProgressBar
            {
                Dock = DockStyle.Fill,
                ForeColor = BrandTheme.PrimaryText,
                BackColor = BrandTheme.CreamAlt
            };

            // Buttons panel
            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _printButton = new NativeButton
            {
                Text = "Print Receipt",
                Width = 200,
                Height = 56,
                Enabled = false
            };
            BrandTheme.StylePrimaryButton(_printButton);
            _printButton.Click += async (s, e) => await PrintReceiptAsync();

            var closeButton = new NativeButton
            {
                Text = "Close",
                Width = 170,
                Height = 56
            };
            BrandTheme.StyleGhostButton(closeButton);
            closeButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            var buttonLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(10, 10, 10, 10)
            };
            buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            buttonLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            buttonLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            buttonLayout.Controls.Add(_printButton, 0, 0);
            buttonLayout.Controls.Add(closeButton, 1, 0);
            buttonPanel.Controls.Add(buttonLayout);

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(_totalLabel = new NativeLabel
            {
                Text = "Total: 0.00",
                Appearance = { Font = BrandTheme.TotalFont, ForeColor = BrandTheme.PrimaryText },
                BackColor = BrandTheme.Surface,
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleRight,
                Padding = new Padding(0, 0, 16, 0),
                AutoSizeMode = NativeLabelAutoSizeMode.None
            }, 0, 2);
            mainLayout.Controls.Add(_progressBar, 0, 3);
            mainLayout.Controls.Add(buttonPanel, 0, 4);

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

                // Load products for reference (active only, so memory filter matches DB search)
                _allProducts = (await _productService.GetAllAsync(CancellationToken))
                    .Where(p => p.IsActive)
                    .ToList();
                BindProductLookup();

                // Load company search method preference
                var company = await _companyService.GetAllAsync(CancellationToken);
                var activeCompany = company.FirstOrDefault(c => c.IsActive);
                _searchMethod = activeCompany?.SearchMethod ?? "Contains";

                // If there's a draft being displayed, load it
                if (_currentDraft != null)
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

                // Load line items from draft
                // In a real implementation, you'd load from SaleTempDetail table
                // For now, we'll reconstruct from the draft data
                _lineItems.Clear();

                // Populate with placeholder lines based on draft net amount
                // This would typically come from the detail table
                _totalLabel.Text = $"Total: {_currentDraft.NetAmount:C2}";

                // Enable print button for active draft
                _printButton.Enabled = _currentDraft.Status == "Active" || _currentDraft.Status == "Draft";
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

        private void DetailsView_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            // Read-only form - no cell value changes allowed
            // Events handled by the original sale form
        }

        private void UpdateTotal()
        {
            decimal total = _lineItems.Sum(l => l.LineTotal);
            _totalLabel.Text = $"Total: {total:C2}";
        }

        private async Task PrintReceiptAsync()
        {
            if (_currentDraft == null)
            {
                ShowInfo("No sale to print.");
                return;
            }

            try
            {
                ShowProgress("Printing receipt...");
                SetWaitCursor(true);
                _printButton.Enabled = false;

                // Generate receipt using report service
                var report = new SaleReceiptReport(_salesService, _productService, _customerService, _translationService);
                await report.PopulateAsync(_currentDraft.Id, CancellationToken);
                using var stream = new MemoryStream();
                report.ExportToPdf(stream);
                var receiptBytes = stream.ToArray();
                // Show receipt in a message box (simplified for read-only form)
                var receiptText = await GenerateReceiptTextAsync(_currentDraft.Id);
                MessageBox.Show(this, receiptText, FormLocalizer.Translate("Receipt") + " - " + FormLocalizer.Translate("Sale") + " #" + _currentDraft.Id, MessageBoxButtons.OK, MessageBoxIcon.Information);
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

        private async Task<string> GenerateReceiptTextAsync(int saleId)
        {
            var report = new SaleReceiptReport(_salesService, _productService, _customerService, _translationService);
            await report.PopulateAsync(saleId, CancellationToken);
            using var stream = new MemoryStream();
            report.ExportToPdf(stream);
            // Generate simple text representation
            var lines = new List<string>
            {
                "MMNext POS - Receipt",
                "====================",
                $"Sale #: {saleId}",
                $"Date: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                $"Customer: Walk-in",
                "----------------------------"
            };
            // We don't have line items in this context, so just show total
            lines.Add("----------------------------");
            lines.Add($"Total: {_currentDraft?.NetAmount:C2}");
            lines.Add("====================");
            lines.Add("Thank you for your purchase!");
            return string.Join(Environment.NewLine, lines);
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
            if (keyData == (Keys.Control | Keys.P))
            {
                _ = PrintReceiptAsync();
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
            if (string.IsNullOrEmpty(searchText)) return;

            // Exact barcode match
            var barcodeMatch = await _productService.GetByBarcodeAsync(searchText, CancellationToken);
            if (barcodeMatch != null)
            {
                AddProductToLine(barcodeMatch);
                ClearProductLookup();
                return;
            }

            // In-memory search fallback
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

            AddProductToLine(matches[0]);
            ClearProductLookup();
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

        private void AddProductToLine(Product product)
        {
            var existing = _lineItems.FirstOrDefault(l => l.ProductId == product.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _detailsGrid.Refresh();
                UpdateTotal();
                return;
            }

            _lineItems.Add(new SaleDetailViewModel
            {
                ProductId = product.Id,
                ProductName = product.Name,
                Sku = product.Sku,
                Quantity = 1,
                UnitPrice = product.Price,
                AvailableStock = product.StockQuantity
            });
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
