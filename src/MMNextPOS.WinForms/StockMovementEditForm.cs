using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraEditors.Repository;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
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

        // UI Controls
        private LookUpEdit _productLookup = null!;
        private LookUpEdit _locationLookup = null!;
        private TextEdit _movementNoEdit = null!;
        private DateEdit _movementDateEdit = null!;
        private ComboBoxEdit _movementTypeCombo = null!;
        private SpinEdit _quantityEdit = null!;
        private TextEdit _reasonEdit = null!;
        private LookUpEdit _supplierLookup = null!;
        private LookUpEdit _customerLookup = null!;
        private CheckEdit _isActiveCheck = null!;
        private MemoEdit _notesEdit = null!;
        private LabelControl _availableStockLabel = null!;
        private GridControl _detailGrid = null!;

        // Data
        private StockMovement _movement = null!;
        private bool _isNew = true;
        private bool _detailsLoaded;
        private bool _referenceDataLoaded;
        private readonly List<Product> _availableProducts = new();
        private readonly BindingList<StockMovementDetailViewModel> _detailLines = new();

        public StockMovementEditForm()
            : this(null, null, null, null, new StockMovement()) { }

        public StockMovementEditForm(
            IInventoryService? inventoryService,
            IProductService? productService,
            ICustomerService? customerService,
            ISupplierService? supplierService,
            StockMovement movement)
        {
            _inventoryService = inventoryService;
            _productService = productService;
            _customerService = customerService;
            _supplierService = supplierService;
            _movement = movement ?? new StockMovement();
            _isNew = _movement.Id == 0;

            InitializeComponent();
            LoadEntityData(_movement);
        }

        private void InitializeComponent()
        {
            this.Text = _isNew ? "New Stock Movement" : "Edit Stock Movement";
            this.Size = new Size(900, 700);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.KeyPreview = true;

            // Main layout
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 14,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 12; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));

            // Movement No
            mainLayout.Controls.Add(CreateLabel("Movement # *:"), 0, 0);
            _movementNoEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 50 }
            };
            mainLayout.Controls.Add(_movementNoEdit, 1, 0);

            // Movement Type
            mainLayout.Controls.Add(CreateLabel("Type *:"), 0, 1);
            _movementTypeCombo = new ComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = DevExpress.XtraEditors.Controls.TextEditStyles.DisableTextEditor }
            };
            _movementTypeCombo.Properties.Items.AddRange(new[] { "Issue", "Receive", "Adjust", "Damaged", "Lost" });
            _movementTypeCombo.SelectedIndex = 0;
            mainLayout.Controls.Add(_movementTypeCombo, 1, 1);

            // Location
            mainLayout.Controls.Add(CreateLabel("Location *:"), 0, 2);
            _locationLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select location...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = DevExpress.XtraEditors.Controls.BestFitMode.BestFitResizePopup,
                    SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoFilter
                }
            };
            _locationLookup.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_locationLookup, 1, 2);

            // Movement Date
            mainLayout.Controls.Add(CreateLabel("Date *:"), 0, 3);
            _movementDateEdit = new DateEdit { Dock = DockStyle.Fill };
            _movementDateEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_movementDateEdit, 1, 3);

            // Product (the persisted detail lines remain read-only in edit mode)
            mainLayout.Controls.Add(CreateLabel("Product *:"), 0, 4);
            _productLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select product...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = BestFitMode.BestFitResizePopup,
                    SearchMode = SearchMode.AutoFilter
                }
            };
            _productLookup.EditValueChanged += (s, e) =>
            {
                if (_isNew)
                    UpdateAvailableStock();
                ValidateForm();
            };
            mainLayout.Controls.Add(_productLookup, 1, 4);

            // Quantity
            mainLayout.Controls.Add(CreateLabel("Quantity *:"), 0, 5);
            _quantityEdit = new SpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 999999, IsFloatValue = false, Increment = 1m }
            };
            _quantityEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_quantityEdit, 1, 5);

            // Available Stock (read-only)
            mainLayout.Controls.Add(CreateLabel("Available Stock:"), 0, 6);
            _availableStockLabel = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { ForeColor = Color.DarkGreen, Font = new Font("Segoe UI", 10, FontStyle.Bold) }
            };
            mainLayout.Controls.Add(_availableStockLabel, 1, 6);

            // Reason
            mainLayout.Controls.Add(CreateLabel("Reason *:"), 0, 7);
            _reasonEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            _reasonEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_reasonEdit, 1, 7);

            // Supplier (for Issue/Damaged/Lost movements)
            mainLayout.Controls.Add(CreateLabel("Supplier:"), 0, 8);
            _supplierLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select supplier...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = DevExpress.XtraEditors.Controls.BestFitMode.BestFitResizePopup,
                    SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_supplierLookup, 1, 8);

            // Customer (for Issue movements)
            mainLayout.Controls.Add(CreateLabel("Customer:"), 0, 9);
            _customerLookup = new LookUpEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    DisplayMember = "Name",
                    ValueMember = "Id",
                    NullText = "Select customer...",
                    ShowHeader = false,
                    AutoHeight = false,
                    BestFitMode = DevExpress.XtraEditors.Controls.BestFitMode.BestFitResizePopup,
                    SearchMode = DevExpress.XtraEditors.Controls.SearchMode.AutoFilter
                }
            };
            mainLayout.Controls.Add(_customerLookup, 1, 9);
            _movementTypeCombo.SelectedIndexChanged += (s, e) => OnMovementTypeChanged();

            // Status
            mainLayout.Controls.Add(CreateLabel("Status *:"), 0, 10);
            _isActiveCheck = new CheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 10);

            // Notes
            mainLayout.Controls.Add(CreateLabel("Notes:"), 0, 11);
            _notesEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { AutoHeight = false, MaxLength = 500 } };
            mainLayout.Controls.Add(_notesEdit, 1, 11);

            // Detail lines grid
            mainLayout.Controls.Add(CreateLabel("Detail Lines:"), 0, 12);
            _detailGrid = new GridControl { Dock = DockStyle.Fill };
            var detailView = new GridView(_detailGrid)
            {
                OptionsView = { ShowGroupPanel = false, ColumnAutoWidth = false },
                OptionsBehavior = { Editable = false }
            };
            detailView.Columns.AddRange(new[]
            {
                new GridColumn { FieldName = "ProductName", Caption = "Product", Width = 150 },
                new GridColumn { FieldName = "Quantity", Caption = "Qty", Width = 80, AppearanceCell = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } } },
                new GridColumn { FieldName = "UnitPrice", Caption = "Unit Cost", Width = 100, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, AppearanceCell = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } } },
                new GridColumn { FieldName = "LineTotal", Caption = "Total", Width = 100, DisplayFormat = { FormatString = "c2", FormatType = DevExpress.Utils.FormatType.Numeric }, AppearanceCell = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } } },
                new GridColumn { FieldName = "SerialNumber", Caption = "Serial", Width = 100 },
                new GridColumn { FieldName = "BatchNumber", Caption = "Batch", Width = 100 },
                new GridColumn { FieldName = "ExpiryDate", Caption = "Expiry", Width = 90, DisplayFormat = { FormatString = "d", FormatType = DevExpress.Utils.FormatType.DateTime } },
                new GridColumn { FieldName = "LocationId", Caption = "Location", Width = 75 },
                new GridColumn { FieldName = "ReferenceDetailId", Caption = "Reference detail", Visible = false },
                new GridColumn { FieldName = "Notes", Caption = "Notes", Width = 150 }
            });
            _detailGrid.MainView = detailView;
            _detailGrid.ViewCollection.Add(detailView);
            _detailGrid.DataSource = _detailLines;
            mainLayout.Controls.Add(_detailGrid, 1, 12);

            // Buttons
            _okButton = new SimpleButton { Text = "Save", Dock = DockStyle.Right, Width = 100 };
            _okButton.Click += async (s, e) => { if (ValidateForm()) await SaveMovementAsync(); };
            _cancelButton = new SimpleButton { Text = "Cancel", Dock = DockStyle.Left, Width = 100 };
            _cancelButton.Click += (s, e) => DialogResult = DialogResult.Cancel;
            mainLayout.Controls.Add(_okButton, 1, 13);
            mainLayout.Controls.Add(_cancelButton, 0, 13);

            Controls.Add(mainLayout);
        }

        public async Task LoadMovementDetailsAsync(CancellationToken cancellationToken = default)
        {
            if (_isNew)
                return;

            if (_inventoryService == null)
                throw new InvalidOperationException("Inventory service is required to load stock movement details.");

            var details = await _inventoryService.GetStockMovementDetailsAsync(_movement.Id, cancellationToken);
            var productsById = new Dictionary<int, Product>();
            var productIds = details.Select(detail => detail.ProductId)
                .Append(_movement.ProductId ?? 0)
                .Where(productId => productId > 0)
                .Distinct();

            foreach (var productId in productIds)
            {
                var product = _productService == null
                    ? null
                    : await _productService.GetByIdAsync(productId, cancellationToken);
                productsById[productId] = product ?? new Product
                {
                    Id = productId,
                    Name = $"Product #{productId}",
                    Sku = string.Empty
                };
            }

            _detailLines.Clear();
            foreach (var detail in details)
            {
                if (!productsById.TryGetValue(detail.ProductId, out var product))
                {
                    product = new Product
                    {
                        Id = detail.ProductId,
                        Name = $"Product #{detail.ProductId}",
                        Sku = string.Empty
                    };
                }

                _detailLines.Add(new StockMovementDetailViewModel
                {
                    ProductId = detail.ProductId,
                    ProductName = product.Name,
                    Sku = product.Sku,
                    Quantity = detail.Quantity,
                    UnitPrice = detail.UnitCost,
                    LineTotal = detail.LineTotal,
                    AvailableStock = product.StockQuantity,
                    SerialNumber = detail.SerialNumber,
                    BatchNumber = detail.BatchNumber,
                    ExpiryDate = detail.ExpiryDate,
                    LocationId = detail.LocationId,
                    ReferenceDetailId = detail.ReferenceDetailId,
                    Notes = detail.Notes
                });
            }

            _productLookup.Properties.DataSource = productsById.Values.ToList();
            _productLookup.Properties.ReadOnly = true;
            _productLookup.EditValue = _movement.ProductId ?? _detailLines.FirstOrDefault()?.ProductId;
            _quantityEdit.Properties.ReadOnly = true;
            var displayedQuantity = _movement.Quantity > 0
                ? _movement.Quantity
                : _detailLines.Sum(detail => detail.Quantity);
            if (displayedQuantity > 0)
                _quantityEdit.Value = displayedQuantity;
            _availableStockLabel.Text = _detailLines.Count > 0
                ? $"Available: {_detailLines[0].AvailableStock:N0}"
                : "Available: --";
            _detailsLoaded = true;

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

            if (_isNew && _productLookup.EditValue == null)
            {
                ShowInfo("Please select a product.");
                return;
            }

            if (!_isNew && !_detailsLoaded)
            {
                ShowInfo("The stock movement details have not finished loading.");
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
                if (_isNew || _locationLookup.EditValue != null)
                    movement.LocationId = (int?)_locationLookup.EditValue;
                movement.Reason = _reasonEdit.Text;
                movement.IsActive = _isActiveCheck.Checked;
                movement.Notes = _notesEdit.Text;
                if (_isNew)
                {
                    movement.ProductId = (int?)_productLookup.EditValue;
                    movement.Quantity = (int)_quantityEdit.Value;
                }

                await PersistMovementAsync(movement, CancellationToken.None);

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

        private async Task PersistMovementAsync(StockMovement movement, CancellationToken cancellationToken)
        {
            var details = _detailLines.Select(line => new StockMovementDetail
            {
                ProductId = line.ProductId,
                Quantity = line.Quantity,
                UnitCost = line.UnitPrice,
                LineTotal = line.LineTotal,
                SerialNumber = line.SerialNumber,
                BatchNumber = line.BatchNumber,
                ExpiryDate = line.ExpiryDate,
                LocationId = line.LocationId,
                ReferenceDetailId = line.ReferenceDetailId,
                Notes = line.Notes
            }).ToList();

            if (movement.Id == 0)
            {
                await _inventoryService!.AddStockMovementAsync(movement, details, cancellationToken);
            }
            else
            {
                await _inventoryService!.UpdateStockMovementAsync(movement, details, cancellationToken);
            }
        }

        protected override bool ValidateForm()
        {
            var isValid = !string.IsNullOrWhiteSpace(_movementNoEdit.Text)
                && _movementTypeCombo.EditValue != null
                && (_isNew
                    ? _productLookup.EditValue != null
                    : _detailsLoaded);
            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var movement = (StockMovement)entity;
            _movement = movement;
            _isNew = movement.Id == 0;
            _detailsLoaded = _isNew;
            _movementNoEdit.Text = movement.MovementNo;
            if (!_movementTypeCombo.Properties.Items.Contains(movement.MovementType))
                _movementTypeCombo.Properties.Items.Add(movement.MovementType);
            _movementTypeCombo.EditValue = movement.MovementType;
            _movementDateEdit.EditValue = movement.MovementDate;
            _locationLookup.EditValue = movement.LocationId;
            _locationLookup.Properties.ReadOnly = !_isNew;
            _productLookup.EditValue = movement.ProductId;
            _productLookup.Properties.ReadOnly = !_isNew;
            _quantityEdit.Properties.ReadOnly = !_isNew;
            if (movement.Quantity > 0)
                _quantityEdit.Value = movement.Quantity;
            _reasonEdit.Text = movement.Reason ?? string.Empty;
            _supplierLookup.EditValue = movement.SupplierId;
            _customerLookup.EditValue = movement.CustomerId;
            _supplierLookup.Properties.ReadOnly = !_isNew;
            _customerLookup.Properties.ReadOnly = !_isNew;
            _isActiveCheck.Checked = movement.IsActive;
            _notesEdit.Text = movement.Notes ?? string.Empty;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            // Handled by SaveMovementAsync
        }

        private LabelControl CreateLabel(string text)
        {
            return new LabelControl
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } },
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
        public decimal LineTotal { get; set; }
        public int AvailableStock { get; set; }
        public string? SerialNumber { get; set; }
        public string? BatchNumber { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public int? LocationId { get; set; }
        public int? ReferenceDetailId { get; set; }
        public string? Notes { get; set; }
    }
}
