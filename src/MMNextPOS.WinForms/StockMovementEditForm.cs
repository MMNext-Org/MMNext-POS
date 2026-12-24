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
    public partial class StockMovementEditForm : EditFormBase
    {
        private readonly IInventoryService? _inventoryService;
        private readonly IProductService? _productService;
        private readonly ICustomerService? _customerService;
        private readonly ISupplierService? _supplierService;
        private readonly ILocationService? _locationService;

        // UI Controls
        private NativeLookUpEdit _productLookup = null!;
        private NativeLookUpEdit _locationLookup = null!;
        private NativeTextEdit _movementNoEdit = null!;
        private NativeDateEdit _movementDateEdit = null!;
        private NativeComboBoxEdit _movementTypeCombo = null!;
        private NativeSpinEdit _quantityEdit = null!;
        private NativeTextEdit _reasonEdit = null!;
        private NativeLookUpEdit _supplierLookup = null!;
        private NativeLookUpEdit _customerLookup = null!;
        private NativeCheckEdit _isActiveCheck = null!;
        private NativeMemoEdit _notesEdit = null!;
        private NativeLabel _availableStockLabel = null!;

        // Data
        private StockMovement _movement = null!;
        private bool _isNew = true;
        private List<StockMovementDetailViewModel> _detailLines = new();

        public StockMovementEditForm()
            : this(null, null, null, null, new StockMovement()) { }

        public StockMovementEditForm(
            IInventoryService? inventoryService,
            IProductService? productService,
            ICustomerService? customerService,
            ISupplierService? supplierService,
            StockMovement movement)
            : this(inventoryService, productService, customerService, supplierService, null, movement)
        {
        }

        public StockMovementEditForm(
            IInventoryService? inventoryService,
            IProductService? productService,
            ICustomerService? customerService,
            ISupplierService? supplierService,
            ILocationService? locationService,
            StockMovement movement)
        {
            _inventoryService = inventoryService;
            _productService = productService;
            _customerService = customerService;
            _supplierService = supplierService;
            _locationService = locationService;
            _movement = movement ?? new StockMovement();
            _isNew = _movement.Id == 0;

            InitializeComponent();
            LoadEntityData(_movement);
        }

        private void InitializeComponent()
        {
            this.Text = _isNew ? "New Stock Movement" : "Edit Stock Movement";
            this.Size = new Size(700, 640);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.KeyPreview = true;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 15,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 12; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _productLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select product...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            _productLookup.EditValueChanged += (s, e) =>
            {
                ValidateForm();
                UpdateAvailableStock();
            };
            _movementDateEdit = new NativeDateEdit { Dock = DockStyle.Fill };

            // Movement No
            mainLayout.Controls.Add(CreateLabel("Movement # *:"), 0, 0);
            _movementNoEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 50 }
            };
            mainLayout.Controls.Add(_movementNoEdit, 1, 0);

            // Movement Type
            mainLayout.Controls.Add(CreateLabel("Type *:"), 0, 1);
            _movementTypeCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _movementTypeCombo.Properties.Items.AddRange(new[] { "Issue", "Receive", "Adjust", "Damaged", "Lost" });
            _movementTypeCombo.SelectedIndex = 0;
            _movementTypeCombo.EditValueChanged += (s, e) => OnMovementTypeChanged();
            mainLayout.Controls.Add(_movementTypeCombo, 1, 1);

            // Product
            mainLayout.Controls.Add(CreateLabel("Product *:"), 0, 2);
            mainLayout.Controls.Add(_productLookup, 1, 2);

            // Movement date
            mainLayout.Controls.Add(CreateLabel("Date *:"), 0, 3);
            mainLayout.Controls.Add(_movementDateEdit, 1, 3);

            // Location
            mainLayout.Controls.Add(CreateLabel("Location:"), 0, 4);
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
            _locationLookup.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_locationLookup, 1, 4);

            // Quantity
            mainLayout.Controls.Add(CreateLabel("Quantity *:"), 0, 5);
            _quantityEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 999999, IsFloatValue = true, Increment = 1m }
            };
            _quantityEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_quantityEdit, 1, 5);

            // Available Stock (read-only)
            mainLayout.Controls.Add(CreateLabel("Available Stock:"), 0, 6);
            _availableStockLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { ForeColor = BrandTheme.Primary, Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold) }
            };
            mainLayout.Controls.Add(_availableStockLabel, 1, 6);

            // Reason
            mainLayout.Controls.Add(CreateLabel("Reason *:"), 0, 7);
            _reasonEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _reasonEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_reasonEdit, 1, 7);

            // Supplier (for Issue/Damaged/Lost movements)
            mainLayout.Controls.Add(CreateLabel("Supplier:"), 0, 8);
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
            mainLayout.Controls.Add(_supplierLookup, 1, 8);

            // Customer (for Issue movements)
            mainLayout.Controls.Add(CreateLabel("Customer:"), 0, 9);
            _customerLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_customerLookup, 1, 9);

            // Status
            mainLayout.Controls.Add(CreateLabel("Status *:"), 0, 10);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 10);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 11);
            _notesEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            mainLayout.Controls.Add(_notesEdit, 1, 11);

            // Detail lines grid (never bound to data in this form)
            mainLayout.Controls.Add(CreateLabel("Detail Lines:"), 0, 12);
            var detailGrid = NativeGridHelper.CreateListGrid();
            detailGrid.Columns.AddRange(
                NativeGridHelper.TextColumn("ProductName", "Product", 150),
                NativeGridHelper.TextColumn("Quantity", "Qty", 80),
                NativeGridHelper.TextColumn("UnitPrice", "Price", 100, "c2"),
                NativeGridHelper.TextColumn("LineTotal", "Total", 100, "c2"),
                NativeGridHelper.TextColumn("AvailableStock", "Stock", 100),
                NativeGridHelper.TextColumn("Actions", "", 80));
            NativeGridHelper.FinalizeColumns<StockMovementDetailViewModel>(detailGrid);
            mainLayout.Controls.Add(detailGrid, 1, 12);

            // Buttons
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            _okButton = new Button { Text = "Save", Dock = DockStyle.Right, Width = 100 };
            _okButton.Click += async (s, e) => { if (ValidateForm()) await SaveMovementAsync(); };
            _cancelButton = new Button { Text = "Cancel", Dock = DockStyle.Left, Width = 100 };
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
            mainLayout.Controls.Add(_okButton, 1, 14);
            mainLayout.Controls.Add(_cancelButton, 0, 14);

            ContentPanel.Controls.Add(mainLayout);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _ = RunAsync(LoadLookupsAsync);
        }

        /// <summary>
        /// Loads product/location/supplier/customer lookup data, then
        /// re-applies the movement's selected values (lookups cannot show
        /// a selection before their data source exists).
        /// </summary>
        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            if (_productService != null)
            {
                var products = await _productService.GetAllAsync(cancellationToken);
                _productLookup.Properties.DataSource = products
                    .Where(p => p.IsActive && !p.IsDeleted)
                    .OrderBy(p => p.Name)
                    .ToList();
            }

            if (_locationService != null)
            {
                var locations = await _locationService.GetAllAsync(cancellationToken);
                _locationLookup.Properties.DataSource = locations.OrderBy(l => l.Name).ToList();
            }

            if (_supplierService != null)
            {
                var suppliers = await _supplierService.GetAllAsync(cancellationToken);
                _supplierLookup.Properties.DataSource = suppliers.OrderBy(x => x.Name).ToList();
            }

            if (_customerService != null)
            {
                var customers = await _customerService.GetAllAsync(cancellationToken);
                _customerLookup.Properties.DataSource = customers.OrderBy(x => x.Name).ToList();
            }

            _productLookup.EditValue = _movement.ProductId;
            _locationLookup.EditValue = _movement.LocationId;
            _supplierLookup.EditValue = _movement.SupplierId;
            _customerLookup.EditValue = _movement.CustomerId;
            OnMovementTypeChanged();
            UpdateAvailableStock();
            ValidateForm();
        }

        private async Task UpdateAvailableStockAsync()
        {
            if (_productLookup.EditValue != null && _inventoryService != null)
            {
                var productId = (int)_productLookup.EditValue;
                var available = await _inventoryService.GetAvailableStockAsync(productId, null, CancellationToken.None);
                _availableStockLabel.Text = $"Available: {available:N0}";
            }
            else
            {
                _availableStockLabel.Text = "Available: --";
            }
        }

        private void UpdateAvailableStock()
        {
            _ = UpdateAvailableStockAsync();
        }

        private void OnMovementTypeChanged()
        {
            // Enable/disable supplier/customer based on movement type
            var type = _movementTypeCombo.EditValue?.ToString();
            var isIssue = type == "Issue";
            var isReceive = type == "Receive";

            _supplierLookup.Visible = isReceive;
            _customerLookup.Visible = isIssue;

            if (!isReceive) _supplierLookup.EditValue = null;
            if (!isIssue) _customerLookup.EditValue = null;
        }

        private async Task SaveMovementAsync()
        {
            // Validate
            if (_movementTypeCombo.EditValue == null)
            {
                ShowInfo("Please select a movement type.");
                return;
            }

            if (_productLookup.EditValue == null)
            {
                ShowInfo("Please select a product.");
                return;
            }

            try
            {
                SetWaitCursor(true);
                _okButton.Enabled = false;
                _cancelButton.Enabled = false;

                var movement = _movement;
                movement.MovementNo = _movementNoEdit.Text;
                movement.MovementType = _movementTypeCombo.Text;
                movement.MovementDate = _movementDateEdit.DateTime;
                movement.LocationId = (int?)_locationLookup.EditValue;
                movement.ProductId = (int?)_productLookup.EditValue;
                movement.SupplierId = (int?)_supplierLookup.EditValue;
                movement.CustomerId = (int?)_customerLookup.EditValue;
                movement.Reason = _reasonEdit.Text;
                movement.IsActive = _isActiveCheck.Checked;
                movement.Notes = _notesEdit.Text;

                // Detail lines: use the grid lines when present, otherwise
                // the single product + quantity entered on this form.
                var details = _detailLines.Select(l => new StockMovementDetail
                {
                    ProductId = l.ProductId,
                    Quantity = l.Quantity,
                    UnitCost = l.UnitPrice,
                    LineTotal = l.LineTotal
                }).ToList();
                if (details.Count == 0 && movement.ProductId.HasValue)
                {
                    int quantity = (int)_quantityEdit.Value;
                    details.Add(new StockMovementDetail
                    {
                        ProductId = movement.ProductId.Value,
                        Quantity = quantity,
                        UnitCost = 0m,
                        LineTotal = 0m
                    });
                }

                // Update stock movement
                await _inventoryService!.AddStockMovementAsync(_movement, details, CancellationToken.None);

                ShowInfo($"Stock movement {movement.MovementNo} saved successfully!");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save stock movement: {ex.Message}");
            }
            finally
            {
                SetWaitCursor(false);
                _okButton.Enabled = true;
                _cancelButton.Enabled = true;
            }
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_movementNoEdit.Text))
                return false;

            if (_productLookup.EditValue == null)
                return false;

            if (_movementTypeCombo.EditValue == null)
                return false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var movement = (StockMovement)entity;
            _movementNoEdit.Text = movement.MovementNo;
            _movementTypeCombo.Text = movement.MovementType;
            _movementDateEdit.EditValue = movement.MovementDate;
            _locationLookup.EditValue = movement.LocationId;
            _productLookup.EditValue = movement.ProductId;
            _supplierLookup.EditValue = movement.SupplierId;
            _customerLookup.EditValue = movement.CustomerId;
            _reasonEdit.Text = movement.Reason ?? string.Empty;
            _isActiveCheck.Checked = movement.IsActive;
            _notesEdit.Text = movement.Notes ?? string.Empty;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            // Handled by SaveMovementAsync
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
    }

    public class StockMovementDetailViewModel
    {
        public int ProductId { get; set; }
        public string ProductName { get; set; } = string.Empty;
        public string Sku { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public int AvailableStock { get; set; }
        public decimal LineTotal => Quantity * UnitPrice;
    }
}
