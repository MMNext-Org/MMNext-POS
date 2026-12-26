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
    public partial class StockIssueForm : EditFormBase
    {
        // Async save sets DialogResult.OK itself on success (see EditFormBase).
        protected override bool CloseOnSaveClick => false;

        private readonly IInventoryService _inventoryService;
        private readonly IProductService _productService;
        private readonly ISupplierService _supplierService;
        private readonly ICustomerService _customerService;
        private readonly ILocationService? _locationService;

        // UI Controls
        private NativeLookUpEdit _productLookup = null!;
        private NativeSpinEdit _quantityEdit = null!;
        private NativeTextEdit _reasonEdit = null!;
        private NativeLookUpEdit _supplierLookup = null!;
        private NativeLookUpEdit _customerLookup = null!;
        private NativeLookUpEdit _locationLookup = null!;
        private NativeDateEdit _issueDateEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;
        private NativeMemoEdit _notesEdit = null!;
        private NativeLabel _availableStockLabel = null!;
        private DataGridView _detailGrid = null!;

        // Data
        private Product _product = null!;
        private bool _isNew = true;
        private BindingList<StockMovementDetail> _detailLines = new();

        public StockIssueForm()
            : this(null, null, null, null, new Product()) { }

        public StockIssueForm(
            IInventoryService? inventoryService,
            IProductService? productService,
            ISupplierService? supplierService,
            ICustomerService? customerService,
            Product product,
            ILocationService? locationService = null)
        {
            _inventoryService = inventoryService!;
            _productService = productService!;
            _supplierService = supplierService!;
            _customerService = customerService!;
            _locationService = locationService;
            _product = product ?? new Product();
            _isNew = _product.Id == 0;

            InitializeComponent();
            LoadEntityData(_product);
        }

        private void InitializeComponent()
        {
            this.Text = "Stock Issue";
            this.Size = new Size(600, 450);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 12,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 11; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
            // Last row fills remaining space for detail grid
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Product
            mainLayout.Controls.Add(CreateLabel("Product *:"), 0, 0);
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
            _productLookup.EditValueChanged += async (s, e) => await UpdateAvailableStockAsync();
            mainLayout.Controls.Add(_productLookup, 1, 0);

            // Quantity
            mainLayout.Controls.Add(CreateLabel("Quantity *:"), 0, 1);
            _quantityEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 999999, IsFloatValue = false, Increment = 1m }
            };
            mainLayout.Controls.Add(_quantityEdit, 1, 1);

            // Available Stock (read-only)
            mainLayout.Controls.Add(CreateLabel("Available Stock:"), 0, 2);
            _availableStockLabel = new NativeLabel
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { ForeColor = Color.DarkGreen, Font = new Font(BrandTheme.FontFamily, 10, FontStyle.Bold) }
            };
            mainLayout.Controls.Add(_availableStockLabel, 1, 2);

            // Reason
            mainLayout.Controls.Add(CreateLabel("Reason *:"), 0, 3);
            _reasonEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            mainLayout.Controls.Add(_reasonEdit, 1, 3);

            // Supplier (for vendor returns)
            mainLayout.Controls.Add(CreateLabel("Supplier:"), 0, 4);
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
            mainLayout.Controls.Add(_supplierLookup, 1, 4);

            // Customer (for customer returns)
            mainLayout.Controls.Add(CreateLabel("Customer:"), 0, 5);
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
            mainLayout.Controls.Add(_customerLookup, 1, 5);

            // Issue Date
            mainLayout.Controls.Add(CreateLabel("Issue Date *:"), 0, 6);
            _issueDateEdit = new NativeDateEdit
            {
                Dock = DockStyle.Fill,
                EditValue = DateTime.Today,
                Properties =
                {
                    AutoHeight = false,
                    CalendarView = NativeCalendarView.Classic
                }
            };
            mainLayout.Controls.Add(_issueDateEdit, 1, 6);

            // Status
            mainLayout.Controls.Add(CreateLabel("Is Active *:"), 0, 7);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 7);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 8);
            _notesEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            mainLayout.Controls.Add(_notesEdit, 1, 8);

            // Location (warehouse/branch this movement applies to)
            mainLayout.Controls.Add(CreateLabel("Location:"), 0, 10);
            _locationLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select location (optional)...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = NativeBestFitMode.BestFitResizePopup,
                    SearchMode = NativeSearchMode.AutoFilter
                }
            };
            _locationLookup.EditValueChanged += async (s, e) => await UpdateAvailableStockAsync();
            mainLayout.Controls.Add(_locationLookup, 1, 10);

            // Detail lines grid - product lines for this entry (fills remaining space)
            mainLayout.Controls.Add(CreateLabel("Detail Lines:"), 0, 11);
            _detailGrid = NativeGridHelper.CreateListGrid();
            _detailGrid.Columns.AddRange(
                NativeGridHelper.TextColumn("ProductId", "Product", 150),
                NativeGridHelper.TextColumn("Quantity", "Qty", 80),
                NativeGridHelper.TextColumn("UnitCost", "Cost", 100, "c2"),
                NativeGridHelper.TextColumn("LineTotal", "Total", 100, "c2"));
            NativeGridHelper.FinalizeColumns<StockMovementDetail>(_detailGrid);
            _detailGrid.DataSource = _detailLines;
            mainLayout.Controls.Add(_detailGrid, 1, 11);

            // Use base class button panel - customize button text and handlers
            _okButton.Text = "Issue";
            _okButton.Click += async (s, e) => { if (ValidateForm()) await SaveIssueAsync(); };
            _cancelButton.Text = "Cancel";
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;

            ContentPanel.Controls.Add(mainLayout);

            _okButton.Enabled = _isNew;
        }

        private async Task UpdateAvailableStockAsync()
        {
            if (_productLookup.EditValue != null)
            {
                var productId = Convert.ToInt32(_productLookup.EditValue);
                var available = await _inventoryService.GetAvailableStockAsync(productId, _locationLookup.EditValue == null ? null : Convert.ToInt32(_locationLookup.EditValue), CancellationToken.None);
                _availableStockLabel.Text = $"Available: {available:N0}";
                var product = await _productService.GetByIdAsync(productId, CancellationToken.None);
                if (product != null)
                    _product = product;
            }
            else
            {
                _availableStockLabel.Text = "Available: --";
            }
        }

        private async Task SaveIssueAsync()
        {
            try
            {
                SetWaitCursor(true);
                _okButton.Enabled = false;
                _cancelButton.Enabled = false;

                var productId = Convert.ToInt32(_productLookup.EditValue!);
                var quantity = (int)_quantityEdit.Value;

                // Guard: block insufficient stock before attempting the decrement.
                var hasStock = await _inventoryService.HasSufficientStockAsync(
                    productId, quantity, null, CancellationToken.None);
                if (!hasStock)
                {
                    var available = await _inventoryService.GetAvailableStockAsync(
                        productId,
                        _locationLookup.EditValue == null ? null : Convert.ToInt32(_locationLookup.EditValue),
                        CancellationToken.None);
                    ShowError($"Insufficient stock for '{_product?.Name ?? $"Product {productId}"}'. Available: {available:N0}, requested: {quantity:N0}.");
                    return;
                }

                var movement = new StockMovement
                {
                    MovementNo = $"ISS-{DateTime.UtcNow:yyyyMMdd-HHmmss}",
                    MovementType = "Issue",
                    ProductId = productId,
                    Quantity = quantity,
                    Reason = _reasonEdit.Text.Trim(),
                    LocationId = _locationLookup.EditValue == null ? null : Convert.ToInt32(_locationLookup.EditValue),
                    IsActive = _isActiveCheck.Checked,
                    Notes = _notesEdit.Text.Trim(),
                    CreatedBy = 1,
                    CreatedAt = DateTime.UtcNow
                };

                // Create detail line
                var detail = new StockMovementDetail
                {
                    ProductId = productId,
                    Quantity = quantity,
                    UnitCost = _product?.Price ?? 0m,
                    LineTotal = quantity * (_product?.Price ?? 0m)
                };

                _detailLines.Add(detail);

                // Add stock movement via service (decrements stock via InventoryService)
                await _inventoryService.AddStockMovementAsync(movement, new[] { detail }, CancellationToken.None);

                ShowInfo($"Stock issue {movement.MovementNo} saved successfully!");
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                ShowError($"Failed to save stock issue: {ex.Message}");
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

            if (string.IsNullOrWhiteSpace(_productLookup.EditValue?.ToString()))
                isValid = false;
            else if (_quantityEdit.EditValue == null || Convert.ToInt32(_quantityEdit.EditValue) <= 0)
                isValid = false;
            else if (_reasonEdit == null || string.IsNullOrWhiteSpace(_reasonEdit.Text))
                isValid = false;
            else if (_supplierLookup.EditValue == null && _customerLookup.EditValue == null)
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var product = (Product)entity;
            _productLookup.EditValue = product.Id;
            _quantityEdit.Value = 1; // Default to 1
            _reasonEdit.Text = "Stock issue";
            _issueDateEdit.EditValue = DateTime.Today;
            _isActiveCheck.Checked = true;

            _ = UpdateAvailableStockAsync();
            _ = PopulateLookupsAsync();

            ValidateForm();
        }

        private async Task PopulateLookupsAsync()
        {
            try
            {
                _productLookup.Properties.DataSource = await _productService.GetAllAsync(CancellationToken.None);
                _supplierLookup.Properties.DataSource = await _supplierService.GetAllAsync(CancellationToken.None);
                _customerLookup.Properties.DataSource = await _customerService.GetAllAsync(CancellationToken.None);
                if (_locationService != null)
                    _locationLookup.Properties.DataSource = await _locationService.GetAllAsync(CancellationToken.None);
            }
            catch
            {
                // Lookup population is non-fatal; form remains usable with empty lookups
            }
        }

        public override void SaveEntityData(object entity)
        {
            // Handled by SaveIssueAsync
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

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { this.DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
