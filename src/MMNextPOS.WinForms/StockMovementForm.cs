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

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Form for stock movements (Issue, Receive, Adjust, Damaged, Lost, Expired, Assembly/Deassembly)
    /// </summary>
    public class StockMovementForm : AsyncFormBase
    {
        private readonly IInventoryService _inventoryService;
        private readonly IProductService _productService;
        private readonly ILocationService _locationService;
        private readonly ISupplierService _supplierService;

        // UI Controls
        private NativeLookUpEdit _movementTypeCombo = null!;
        private NativeLookUpEdit _locationLookup = null!;
        private NativeLookUpEdit _supplierLookup = null!;
        private NativeDateEdit _movementDateEdit = null!;
        private NativeTextEdit _referenceNoEdit = null!;
        private NativeMemoEdit _notesEdit = null!;

        private DataGridView _detailsGrid = null!;
        private NativeButton _addLineButton = null!;
        private NativeButton _removeLineButton = null!;
        private NativeLabel _totalLabel = null!;
        private NativeButton _saveButton = null!;
        private NativeButton _cancelButton = null!;

        private BindingList<StockMovementDetailViewModel> _lineItems = new();
        private List<Product> _allProducts = new();
        private int? _editingMovementId = null;

        public StockMovementForm(
            IInventoryService inventoryService,
            IProductService productService,
            ILocationService locationService,
            ISupplierService supplierService)
        {
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeComponent();
            this.Load += async (s, e) => await LoadReferenceDataAsync();
        }

        public StockMovementForm(
            IInventoryService inventoryService,
            IProductService productService,
            ILocationService locationService,
            ISupplierService supplierService,
            int movementId) : this(inventoryService, productService, locationService, supplierService)
        {
            _editingMovementId = movementId;
        }

        private void InitializeComponent()
        {
            this.Text = "Stock Movement";
            this.Size = new Size(1000, 700);
            this.MinimumSize = new Size(900, 600);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.KeyPreview = true;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(10)
            };
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));  // Header
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // Grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));  // Total
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));  // Buttons

            // Header panel
            var headerPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 6,
                RowCount = 3,
                Padding = new Padding(10)
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 30));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            // Movement Type
            headerLayout.Controls.Add(CreateLabel("Type *:"), 0, 0);
            _movementTypeCombo = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Value",
                    NullText = "Select type...",
                    ShowHeader = false,
                    AutoHeight = false,
                    TextEditStyle = NativeTextEditStyle.DisableTextEditor
                }
            };
            _movementTypeCombo.Properties.DataSource = new[]
            {
                new { Value = "Issue", Name = "Issue (Out)" },
                new { Value = "Receive", Name = "Receive (In)" },
                new { Value = "Adjust", Name = "Adjustment" },
                new { Value = "Damaged", Name = "Damaged" },
                new { Value = "Lost", Name = "Lost" },
                new { Value = "Expired", Name = "Expired" },
                new { Value = "Assembly", Name = "Assembly (BOM)" },
                new { Value = "Deassembly", Name = "Deassembly" },
            };
            _movementTypeCombo.EditValueChanged += (s, e) => OnMovementTypeChanged();
            headerLayout.Controls.Add(_movementTypeCombo, 1, 0);

            // Location
            headerLayout.Controls.Add(CreateLabel("Location *:"), 2, 0);
            _locationLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select location...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            headerLayout.Controls.Add(_locationLookup, 3, 0);

            // Supplier (for Receive)
            headerLayout.Controls.Add(CreateLabel("Supplier:"), 4, 0);
            _supplierLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select supplier...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            headerLayout.Controls.Add(_supplierLookup, 5, 0);

            // Movement Date
            headerLayout.Controls.Add(CreateLabel("Date *:"), 0, 1);
            _movementDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                EditValue = DateTime.Today,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            headerLayout.Controls.Add(_movementDateEdit, 1, 1);

            // Reference No
            headerLayout.Controls.Add(CreateLabel("Ref #:"), 2, 1);
            _referenceNoEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 50 }
            };
            headerLayout.Controls.Add(_referenceNoEdit, 3, 1);

            // Notes
            headerLayout.Controls.Add(CreateLabel("Notes:"), 0, 2);
            _notesEdit = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Properties = { AutoHeight = false, MaxLength = 500 }
            };
            headerLayout.Controls.Add(_notesEdit, 1, 2);
            headerLayout.SetColumnSpan(_notesEdit, 5);

            headerPanel.Controls.Add(headerLayout);
            mainLayout.Controls.Add(headerPanel, 0, 0);

            // Details Grid (native DataGridView; Qty/Unit Price editable,
            // everything else read-only, as with the old spin editors)
            _detailsGrid = NativeGridHelper.CreateEditableGrid();
            _detailsGrid.Columns.AddRange(new DataGridViewColumn[]
            {
                NativeGridHelper.TextColumn("ProductName", "Product", 250),
                NativeGridHelper.TextColumn("Sku", "SKU", 100),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("Quantity", "Qty", 80)),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("UnitCost", "Unit Cost", 100, "c2")),
                NativeGridHelper.TextColumn("LineTotal", "Total", 120, "c2"),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("SerialNumber", "Serial #", 120)),
                NativeGridHelper.MakeEditable(NativeGridHelper.TextColumn("Notes", "Notes", 150))
            });
            _detailsGrid.CellValueChanged += DetailsView_CellValueChanged;
            _detailsGrid.DataSource = _lineItems;

            // Add/Remove line buttons
            var lineButtonsPanel = new NativePanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                BorderStyle = BorderStyle.None
            };

            _addLineButton = new NativeButton
            {
                Text = "Add Line",
                Location = new Point(10, 5),
                Width = 100,
                Height = 30
            };
            _addLineButton.Click += async (s, e) => await AddProductLineAsync();

            _removeLineButton = new NativeButton
            {
                Text = "Remove Line",
                Location = new Point(120, 5),
                Width = 100,
                Height = 30
            };
            _removeLineButton.Click += (s, e) => RemoveSelectedLine();

            lineButtonsPanel.Controls.Add(_addLineButton);
            lineButtonsPanel.Controls.Add(_removeLineButton);

            // Total panel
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

            // Bottom buttons
            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };

            _saveButton = new NativeButton
            {
                Text = "Save",
                Location = new Point(10, 15),
                Width = 100,
                Height = 35
            };
            _saveButton.Click += async (s, e) => await SaveMovementAsync();

            _cancelButton = new NativeButton
            {
                Text = "Cancel",
                Location = new Point(120, 15),
                Width = 100,
                Height = 35
            };
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;

            buttonPanel.Controls.Add(_saveButton);
            buttonPanel.Controls.Add(_cancelButton);

            // Assemble
            mainLayout.Controls.Add(headerPanel, 0, 0);
            mainLayout.Controls.Add(_detailsGrid, 0, 1);
            mainLayout.Controls.Add(totalPanel, 0, 2);
            mainLayout.Controls.Add(lineButtonsPanel, 1, 1);
            mainLayout.Controls.Add(buttonPanel, 0, 3);

            Controls.Add(mainLayout);
            Controls.Add(lineButtonsPanel);
        }

        private NativeLabel CreateLabel(string text)
        {
            return new NativeLabel
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
        }

        private async Task LoadReferenceDataAsync()
        {
            try
            {
                SetWaitCursor(true);

                // Load locations
                var locations = await _locationService.GetAllAsync(CancellationToken);
                _locationLookup.Properties.DataSource = locations.Where(l => l.IsActive).ToList();
                _locationLookup.Properties.DisplayMember = "Name";
                _locationLookup.Properties.ValueMember = "Id";
                _locationLookup.Properties.NullText = "Select location...";
                _locationLookup.Properties.ShowHeader = false;
                _locationLookup.Properties.AutoHeight = false;
                _locationLookup.Properties.BestFitMode = NativeBestFitMode.BestFitResizePopup;
                _locationLookup.Properties.SearchMode = NativeSearchMode.AutoFilter;
                _locationLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Name"));
                _locationLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Code", "Code"));
                _locationLookup.Properties.Columns["Id"].Visible = false;
                _locationLookup.Properties.Columns["Address"].Visible = false;
                _locationLookup.Properties.Columns["City"].Visible = false;
                _locationLookup.Properties.Columns["Phone"].Visible = false;
                _locationLookup.Properties.Columns["Email"].Visible = false;
                _locationLookup.Properties.Columns["IsActive"].Visible = false;
                _locationLookup.Properties.Columns["CreatedAt"].Visible = false;
                _locationLookup.Properties.Columns["UpdatedAt"].Visible = false;

                // Load suppliers
                var suppliers = await _supplierService.GetAllAsync(CancellationToken);
                _supplierLookup.Properties.DataSource = suppliers.Where(s => s.IsActive).ToList();
                _supplierLookup.Properties.DisplayMember = "Name";
                _supplierLookup.Properties.ValueMember = "Id";
                _supplierLookup.Properties.NullText = "Select supplier...";
                _supplierLookup.Properties.ShowHeader = false;
                _supplierLookup.Properties.AutoHeight = false;
                _supplierLookup.Properties.BestFitMode = NativeBestFitMode.BestFitResizePopup;
                _supplierLookup.Properties.SearchMode = NativeSearchMode.AutoFilter;
                _supplierLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Name", "Name"));
                _supplierLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Code", "Code"));
                _supplierLookup.Properties.Columns["Id"].Visible = false;
                _supplierLookup.Properties.Columns["Address"].Visible = false;
                _supplierLookup.Properties.Columns["City"].Visible = false;
                _locationLookup.Properties.Columns["Country"].Visible = false;
                _locationLookup.Properties.Columns["Phone"].Visible = false;
                _locationLookup.Properties.Columns["Email"].Visible = false;
                _supplierLookup.Properties.Columns["ContactPerson"].Visible = false;
                _supplierLookup.Properties.Columns["TaxId"].Visible = false;
                _supplierLookup.Properties.Columns["CreditLimit"].Visible = false;
                _supplierLookup.Properties.Columns["PaymentTermDays"].Visible = false;
                _supplierLookup.Properties.Columns["IsActive"].Visible = false;
                _supplierLookup.Properties.Columns["CreatedAt"].Visible = false;
                _supplierLookup.Properties.Columns["UpdatedAt"].Visible = false;

                // Load products for lookup in AddProductLineAsync
                var products = await _productService.GetAllAsync(CancellationToken);
                _allProducts = products.Where(p => p.IsActive).ToList();

                if (_editingMovementId.HasValue)
                {
                    // Load existing movement for editing
                    // Would need a GetByIdAsync on IInventoryService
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

        private void OnMovementTypeChanged()
        {
            // Show/hide supplier field based on movement type
            var type = _movementTypeCombo.EditValue?.ToString();
            var isReceive = type == "Receive";
            _supplierLookup.Visible = isReceive;
        }

        private Task AddProductLineAsync()
        {
            // Product selector dialog
            using var selector = new ProductSelectorForm(_allProducts);
            if (selector.ShowDialog(this) != DialogResult.OK || selector.SelectedProduct == null)
                return Task.CompletedTask;

            var selectedProduct = selector.SelectedProduct;

            var existing = _lineItems.FirstOrDefault(l => l.ProductId == selectedProduct.Id);
            if (existing != null)
            {
                existing.Quantity++;
                _detailsGrid.Refresh();
                UpdateTotal();
                return Task.CompletedTask;
            }

            var line = new StockMovementDetailViewModel
            {
                ProductId = selectedProduct.Id,
                ProductName = selectedProduct.Name,
                Sku = selectedProduct.Sku,
                Quantity = 1,
                UnitCost = selectedProduct.Price,
                AvailableStock = selectedProduct.StockQuantity
            };

            _lineItems.Add(line);
            NativeGridHelper.BestFitColumns(_detailsGrid);
            UpdateTotal();
            return Task.CompletedTask;
        }

        private void RemoveSelectedLine()
        {
            if (_detailsGrid.CurrentRow?.DataBoundItem is StockMovementDetailViewModel line)
            {
                _lineItems.Remove(line);
                UpdateTotal();
            }
        }

        private void DetailsView_CellValueChanged(object? sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            var fieldName = _detailsGrid.Columns[e.ColumnIndex].DataPropertyName;
            if (fieldName != "Quantity" && fieldName != "UnitCost") return;
            if (_detailsGrid.Rows[e.RowIndex].DataBoundItem is not StockMovementDetailViewModel line) return;

            // Spin-editor ranges were Qty 1..9999, Unit Cost 0..999999.
            if (line.Quantity < 1) line.Quantity = 1;
            if (line.Quantity > 9999) line.Quantity = 9999;
            if (line.UnitCost < 0) line.UnitCost = 0;
            if (line.UnitCost > 999999) line.UnitCost = 999999;
            _detailsGrid.InvalidateRow(e.RowIndex);
            UpdateTotal();
        }

        private void UpdateTotal()
        {
            decimal total = _lineItems.Sum(l => l.LineTotal);
            _totalLabel.Text = $"Total: {total:C2}";
        }

        private async Task SaveMovementAsync()
        {
            if (!_lineItems.Any())
            {
                ShowInfo("Please add at least one line item.");
                return;
            }

            // Validate based on movement type
            var type = _movementTypeCombo.EditValue?.ToString();
            if (string.IsNullOrEmpty(type))
            {
                ShowInfo("Please select a movement type.");
                return;
            }

            if (_locationLookup.EditValue == null)
            {
                ShowInfo("Please select a location.");
                return;
            }

            if (_movementDateEdit.EditValue == null)
            {
                ShowInfo("Please select a date.");
                return;
            }

            if (type == "Receive" && _supplierLookup.EditValue == null)
            {
                ShowInfo("Please select a supplier for Receive movements.");
                return;
            }

            try
            {
                SetWaitCursor(true);

                var movement = new StockMovement
                {
                    MovementNo = $"STK-{DateTime.Now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpper()}",
                    MovementType = _movementTypeCombo.EditValue?.ToString() ?? "Adjust",
                    MovementDate = _movementDateEdit.DateTime,
                    LocationId = Convert.ToInt32(_locationLookup.EditValue),
                    SupplierId = _supplierLookup.EditValue != null ? Convert.ToInt32(_supplierLookup.EditValue) : null,
                    Reason = _notesEdit.Text,
                    Status = "Active",
                    CreatedByUserId = 1 // Would come from auth context
                };

                var details = _lineItems.Select(l => new StockMovementDetail
                {
                    ProductId = l.ProductId,
                    Quantity = l.Quantity,
                    UnitCost = l.UnitCost,
                    SerialNumber = l.SerialNumber,
                    Notes = l.Notes
                }).ToList();

                var createdMovement = await _inventoryService.AddStockMovementAsync(movement, details, CancellationToken);

                ShowInfo($"Stock movement {createdMovement.MovementNo} created successfully!");
                this.DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save stock movement: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
            }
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
                _ = SaveMovementAsync();
                return true;
            }
            if (keyData == Keys.Enter && _referenceNoEdit?.Focused == true)
            {
                // Would need search box
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        #region ViewModel

        private class StockMovementDetailViewModel
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = string.Empty;
            public string Sku { get; set; } = string.Empty;
            public int Quantity { get; set; }
            public decimal UnitCost { get; set; }
            public int AvailableStock { get; set; }
            public string? SerialNumber { get; set; }
            public string? Notes { get; set; }
            public decimal LineTotal => Quantity * UnitCost;
        }

        #endregion
    }
}
