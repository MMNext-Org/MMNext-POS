using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Form for holding and resuming a sale draft.
    /// Allows users to pause an in-progress sale and resume later.
    /// </summary>
    public class SalesHoldForm : AsyncFormBase
    {
        private readonly ISalesService _salesService;
        private readonly ISaleTempService _saleTempService;
        private readonly IProductService _productService;
        private readonly ICustomerService _customerService;

        // UI Controls - matching NewSaleForm pattern
        private NativeLookUpEdit _customerLookup = null!;
        private DataGridView _detailsGrid = null!;
        private NativeButton _addLineButton = null!;
        private NativeButton _removeLineButton = null!;
        private NativeButton _resumeButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeLabel _totalLabel = null!;
        private NativeTextEdit _searchProductBox = null!;
        private NativeButton _printButton = null!;
        private BindingList<SaleDetailViewModel> _lineItems = new();

        // Cache for products (for lookup/resume)
        private List<Product> _allProducts = new();

        // Current draft being held
        private SaleTemp? _currentDraft = null;

        public SalesHoldForm(
            ISalesService salesService,
            ISaleTempService saleTempService,
            IProductService productService,
            ICustomerService customerService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _saleTempService = saleTempService ?? throw new ArgumentNullException(nameof(saleTempService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeComponent();
            this.Load += async (s, e) => await LoadReferenceDataAsync();
        }

        private void InitializeComponent()
        {
            this.Text = "Hold Sale";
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
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // Line buttons
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Buttons

            // Header panel (Customer + Product search)
            var headerPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 1,
                Padding = new Padding(5)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));   // Customer label
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));    // Customer lookup
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));   // Product label
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));    // Product search
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            var customerLabel = new NativeLabel
            {
                Text = "Customer:",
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

            var productSearchLabel = new NativeLabel
            {
                Text = "Product:",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Near } }
            };
            _searchProductBox = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { NullValuePrompt = "Type product name or SKU..." }
            };
            _searchProductBox.EditValueChanged += (s, e) => FilterProducts();

            headerLayout.Controls.Add(customerLabel, 0, 0);
            headerLayout.Controls.Add(_customerLookup, 1, 0);
            headerLayout.Controls.Add(productSearchLabel, 2, 0);
            headerLayout.Controls.Add(_searchProductBox, 3, 0);

            headerPanel.Controls.Add(headerLayout);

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

            // Buttons for adding/removing lines
            var lineButtonsPanel = new NativePanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                BorderStyle = BorderStyle.None
            };

            _addLineButton = new NativeButton
            {
                Text = "Add Product",
                Location = new Point(10, 5),
                Width = 120,
                Height = 48
            };
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _removeLineButton = new NativeButton
            {
                Text = "Remove Line",
                Location = new Point(140, 5),
                Width = 120,
                Height = 48
            };
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();

            lineButtonsPanel.Controls.Add(_addLineButton);
            lineButtonsPanel.Controls.Add(_removeLineButton);

            // Total label panel
            var totalPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _totalLabel = new NativeLabel
            {
                Text = "Total: 0.00",
                Appearance = { Font = new Font(BrandTheme.FontFamily, 16, FontStyle.Bold), ForeColor = Color.DarkGreen },
                Location = new Point(10, 10),
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Size = new Size(300, 30)
            };
            totalPanel.Controls.Add(_totalLabel);

            // Bottom buttons - Resume and Cancel
            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _resumeButton = new NativeButton
            {
                Text = "Resume Sale",
                Location = new Point(10, 15),
                Width = 120,
                Height = 48
            };
            _resumeButton.Click += async (s, e) => await ResumeSaleAsync();

            _cancelButton = new NativeButton
            {
                Text = "Cancel",
                Location = new Point(140, 15),
                Width = 100,
                Height = 48
            };
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            _printButton = new NativeButton
            {
                Text = "Print Receipt",
                Location = new Point(250, 15),
                Width = 100,
                Height = 48,
                Enabled = false
            };
            _printButton.Click += async (s, e) => await PrintReceiptAsync();

            buttonPanel.Controls.Add(_resumeButton);
            buttonPanel.Controls.Add(_cancelButton);
            buttonPanel.Controls.Add(_printButton);

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(totalPanel, 0, 2);
            mainLayout.Controls.Add(lineButtonsPanel, 0, 3);
            mainLayout.Controls.Add(buttonPanel, 0, 4);

            this.Controls.Add(mainLayout);
        }

        private async Task LoadReferenceDataAsync()
        {
            try
            {
                SetWaitCursor(true);

                // Load customers
                var customers = await _customerService.GetAllAsync(CancellationToken);
                _customerLookup.Properties.DataSource = customers;

                // Load products for lookup
                _allProducts = (await _productService.GetAllAsync(CancellationToken)).ToList();

                // If there's a draft being held, load it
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
                SetWaitCursor(false);
            }
        }

        private Task LoadDraftAsync()
        {
            if (_currentDraft == null) return Task.CompletedTask;

            try
            {
                SetWaitCursor(true);

                // Load customer
                if (_currentDraft.CustomerId.HasValue)
                {
                    _customerLookup.EditValue = _currentDraft.CustomerId.Value;
                }

                // Load existing line items from draft
                // In a real implementation, you'd load from SaleTempDetail table
                // For now, we'll reconstruct from the draft's net amount
                _totalLabel.Text = $"Total: {_currentDraft.NetAmount:C2}";

                // Populate line items placeholder (would need detail service)
                // For now, show basic info
                _lineItems.Clear();
                UpdateTotal();

                // Enable print button for resumed draft
                _printButton.Enabled = true;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to load draft: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }

            return Task.CompletedTask;
        }

        private void FilterProducts()
        {
            // Could implement a dropdown popup with filtered products
            // For now, we'll use a simple approach - the user types and presses Enter or clicks Add Product
        }

        private Task AddProductLineAsync()
        {
            var searchText = _searchProductBox.EditValue?.ToString()?.Trim();
            if (string.IsNullOrEmpty(searchText))
            {
                ShowInfo("Please enter a product name or SKU to search.");
                return Task.CompletedTask;
            }

            var matches = _allProducts.Where(p =>
                p.Name.Contains(searchText, StringComparison.OrdinalIgnoreCase) ||
                p.Sku.Contains(searchText, StringComparison.OrdinalIgnoreCase)).ToList();

            if (!matches.Any())
            {
                ShowInfo($"No product found matching '{searchText}'.");
                return Task.CompletedTask;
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
                    return Task.CompletedTask;
                selectedProduct = selector.SelectedProduct;
            }

            // Check if already in lines
            var existing = _lineItems.FirstOrDefault(l => l.ProductId == selectedProduct.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _detailsGrid.Refresh();
                UpdateTotal();
                return Task.CompletedTask;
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
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
            return Task.CompletedTask;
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
        }

        private async Task ResumeSaleAsync()
        {
            // Validate
            if (_customerLookup.EditValue == null)
            {
                ShowInfo("Please select a customer.");
                return;
            }

            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one product line before resuming.");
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
                SetWaitCursor(true);
                _resumeButton.Enabled = false;
                _cancelButton.Enabled = false;

                var customerId = Convert.ToInt32(_customerLookup.EditValue);

                // Build sale from held draft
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

                // Update the sale temp draft and complete the sale
                if (_currentDraft != null)
                {
                    // Update existing draft with new data
                    _currentDraft.CustomerId = customerId;
                    _currentDraft.CustomerName = _customerLookup.Text;
                    _currentDraft.SaleDate = DateTime.UtcNow;
                    _currentDraft.TotalAmount = sale.TotalAmount;
                    _currentDraft.NetAmount = _lineItems.Sum(l => l.LineTotal);
                    _currentDraft.DiscountAmount = 0;
                    _currentDraft.TaxAmount = 0;
                    _currentDraft.NetAmount = _lineItems.Sum(l => l.LineTotal);
                    _currentDraft.Status = "Active";
                    _currentDraft.Notes = "Resumed from hold";

                    await _saleTempService.UpdateAsync(_currentDraft, CancellationToken);
                }
                else
                {
                    // Create new draft
                    var draft = new SaleTemp
                    {
                        CustomerId = customerId,
                        CustomerName = _customerLookup.Text,
                        SaleDate = DateTime.UtcNow,
                        TotalAmount = sale.TotalAmount,
                        NetAmount = _lineItems.Sum(l => l.LineTotal),
                        Status = "Active"
                    };
                    var createdDraft = await _saleTempService.AddAsync(draft, CancellationToken);
                    _currentDraft = createdDraft;
                }

                ShowInfo($"Sale resumed successfully! Sale #{_currentDraft?.Id ?? 0}");
                _printButton.Enabled = true;
                this.DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to resume sale: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
                _resumeButton.Enabled = true;
                _cancelButton.Enabled = true;
            }
        }

        private Task PrintReceiptAsync()
        {
            if (_currentDraft == null)
            {
                ShowInfo("No sale to print.");
                return Task.CompletedTask;
            }

            try
            {
                SetWaitCursor(true);
                _printButton.Enabled = false;

                // Generate receipt using the draft data
                var receipt = GenerateReceiptText();
                MessageBox.Show(this, receipt, FormLocalizer.Translate("Receipt") + " - " + FormLocalizer.Translate("Sale") + " #" + _currentDraft.Id, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowError($"Failed to print receipt: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
                _printButton.Enabled = true;
            }

            return Task.CompletedTask;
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
                _ = ResumeSaleAsync();
                return true;
            }
            if (keyData == Keys.F2)
            {
                _ = AddProductLineAsync();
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
            public int AvailableStock { get; set; }
            public decimal LineTotal => Quantity * UnitPrice;
        }

        #endregion
    }

    /// <summary>
    /// Dialog for selecting a product from a list of matches.
    /// </summary>
    public class ProductSelectorForm : Form
    {
        public Product? SelectedProduct { get; private set; }

        private readonly DataGridView _grid = NativeGridHelper.CreateListGrid();
        private readonly NativeButton _okButton = new();
        private readonly NativeButton _cancelButton = new();

        public ProductSelectorForm(IEnumerable<Product> products)
        {
            this.Text = "Select Product";
            this.Size = new Size(700, 400);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(10)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));

            _grid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("Id", "Product #", 80),
                NativeGridHelper.TextColumn("Name", "Name", 250),
                NativeGridHelper.TextColumn("Sku", "SKU", 120),
                NativeGridHelper.TextColumn("Price", "Price", 100, "c2"),
                NativeGridHelper.TextColumn("StockQuantity", "Stock", 80)
            });
            NativeGridHelper.FinalizeColumns<Product>(_grid);
            _grid.DataSource = new SortableBindingList<Product>(products);
            _grid.DoubleClick += (s, e) => { if (_grid.CurrentRow != null) AcceptSelection(); };

            var buttonPanel = new NativePanel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None };
            _okButton.Text = "Select";
            _okButton.Location = new Point(10, 10);
            _okButton.Width = 100;
            _okButton.Height = 48;
            _okButton.Click += (s, e) => AcceptSelection();

            _cancelButton.Text = "Cancel";
            _cancelButton.Location = new Point(120, 10);
            _cancelButton.Width = 100;
            _cancelButton.Height = 48;
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_okButton);
            buttonPanel.Controls.Add(_cancelButton);

            layout.Controls.Add(_grid, 0, 0);
            layout.Controls.Add(buttonPanel, 0, 1);
            this.Controls.Add(layout);
            // Plain Form (not AsyncFormBase): localize explicitly.
            FormLocalizer.Localize(this);
        }

        private void AcceptSelection()
        {
            var row = _grid.CurrentRow?.DataBoundItem as Product;
            if (row != null)
            {
                SelectedProduct = row;
                this.DialogResult = DialogResult.OK;
            }
        }
    }
}
