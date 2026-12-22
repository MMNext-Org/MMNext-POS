using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Product master data entry form. Supports create and edit modes.
    /// Stock quantity is only editable on create; afterward it is managed by
    /// Stock Entry / Stock Issue / Stock Adjustment operations so that every
    /// stock change is audited through a movement record.
    /// </summary>
    public partial class ProductEditForm : EditFormBase
    {
        private Product _product = null!;
        private readonly IProductService _productService;
        private readonly bool _isNew;

        private NativeTextEdit _skuEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeTextEdit _barcodeEdit = null!;
        private NativeTextEdit _priceEdit = null!;
        private NativeTextEdit _stockEdit = null!;
        private NativeTextEdit _minStockEdit = null!;
        private NativeTextEdit _reorderPointEdit = null!;
        private NativeTextEdit _maxStockEdit = null!;
        private NativeTextEdit _shelfLifeEdit = null!;
        private NativeCheckEdit _serialTrackedCheck = null!;
        private NativeCheckEdit _batchTrackedCheck = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        public ProductEditForm(IProductService productService) : this(productService, new Product()) { }

        public ProductEditForm(IProductService productService, Product product)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _product = product ?? new Product();
            _isNew = _product.Id == 0;

            InitializeComponent();
            LoadEntityData(_product);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Product" : "Edit Product";
            Size = new Size(620, 680);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 14,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 14; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // SKU *
            mainLayout.Controls.Add(CreateLabel("SKU *:"), 0, 0);
            _skuEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _skuEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_skuEdit, 1, 0);

            // Name *
            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, 1);

            // Barcode
            mainLayout.Controls.Add(CreateLabel("Barcode:"), 0, 2);
            _barcodeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _barcodeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_barcodeEdit, 1, 2);

            // Price
            mainLayout.Controls.Add(CreateLabel("Price:"), 0, 3);
            _priceEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            _priceEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_priceEdit, 1, 3);

            // Stock Quantity (create only)
            mainLayout.Controls.Add(CreateLabel("Initial Stock:"), 0, 4);
            _stockEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            _stockEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_stockEdit, 1, 4);

            // Min Stock Alert Level
            mainLayout.Controls.Add(CreateLabel("Min Stock:"), 0, 5);
            _minStockEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_minStockEdit, 1, 5);

            // Reorder Point
            mainLayout.Controls.Add(CreateLabel("Reorder Point:"), 0, 6);
            _reorderPointEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_reorderPointEdit, 1, 6);

            // Max Stock Level
            mainLayout.Controls.Add(CreateLabel("Max Stock:"), 0, 7);
            _maxStockEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_maxStockEdit, 1, 7);

            // Shelf Life Days
            mainLayout.Controls.Add(CreateLabel("Shelf Life (days):"), 0, 8);
            _shelfLifeEdit = new NativeTextEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_shelfLifeEdit, 1, 8);

            // Serial Tracked
            mainLayout.Controls.Add(CreateLabel("Serial Tracked:"), 0, 9);
            _serialTrackedCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_serialTrackedCheck, 1, 9);

            // Batch Tracked
            mainLayout.Controls.Add(CreateLabel("Batch Tracked:"), 0, 10);
            _batchTrackedCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_batchTrackedCheck, 1, 10);

            // Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 11);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 11);

            ContentPanel.Controls.Add(mainLayout);
        }

        protected override bool ValidateForm()
        {
            ClearErrors();
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_skuEdit.Text))
            {
                SetFieldError(_skuEdit, "SKU is required");
                isValid = false;
            }

            if (string.IsNullOrWhiteSpace(_nameEdit.Text))
            {
                SetFieldError(_nameEdit, "Name is required");
                isValid = false;
            }

            if (!string.IsNullOrWhiteSpace(_priceEdit.Text))
            {
                if (!decimal.TryParse(_priceEdit.Text, out var price) || price < 0m)
                {
                    SetFieldError(_priceEdit, "Price must be a non-negative number");
                    isValid = false;
                }
            }

            if (_isNew && !string.IsNullOrWhiteSpace(_stockEdit.Text))
            {
                if (!int.TryParse(_stockEdit.Text, out var stock) || stock < 0)
                {
                    SetFieldError(_stockEdit, "Initial Stock must be a non-negative integer");
                    isValid = false;
                }
            }

            // Optional integer fields validation
            if (!string.IsNullOrWhiteSpace(_minStockEdit.Text))
            {
                if (!int.TryParse(_minStockEdit.Text, out var minStock) || minStock < 0)
                {
                    SetFieldError(_minStockEdit, "Min Stock must be a non-negative integer");
                    isValid = false;
                }
            }

            if (!string.IsNullOrWhiteSpace(_reorderPointEdit.Text))
            {
                if (!int.TryParse(_reorderPointEdit.Text, out var reorder) || reorder < 0)
                {
                    SetFieldError(_reorderPointEdit, "Reorder Point must be a non-negative integer");
                    isValid = false;
                }
            }

            if (!string.IsNullOrWhiteSpace(_maxStockEdit.Text))
            {
                if (!int.TryParse(_maxStockEdit.Text, out var maxStock) || maxStock < 0)
                {
                    SetFieldError(_maxStockEdit, "Max Stock must be a non-negative integer");
                    isValid = false;
                }
            }

            if (!string.IsNullOrWhiteSpace(_shelfLifeEdit.Text))
            {
                if (!int.TryParse(_shelfLifeEdit.Text, out var shelfLife) || shelfLife < 0)
                {
                    SetFieldError(_shelfLifeEdit, "Shelf Life must be a non-negative integer");
                    isValid = false;
                }
            }

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var product = (Product)entity;
            _skuEdit.Text = product.Sku ?? string.Empty;
            _nameEdit.Text = product.Name ?? string.Empty;
            _barcodeEdit.Text = product.Barcode ?? string.Empty;
            _priceEdit.Text = product.Price.ToString("0.##");
            _stockEdit.Text = product.StockQuantity.ToString();
            _stockEdit.Enabled = _isNew; // stock is only set on create
            _minStockEdit.Text = product.MinStockAlertLevel?.ToString() ?? string.Empty;
            _reorderPointEdit.Text = product.ReorderPoint?.ToString() ?? string.Empty;
            _maxStockEdit.Text = product.MaxStockLevel?.ToString() ?? string.Empty;
            _shelfLifeEdit.Text = product.ShelfLifeDays?.ToString() ?? string.Empty;
            _serialTrackedCheck.Checked = product.SerialTracked;
            _batchTrackedCheck.Checked = product.BatchTracked;
            _isActiveCheck.Checked = product.IsActive;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var product = (Product)entity;
            product.Sku = _skuEdit.Text.Trim();
            product.Name = _nameEdit.Text.Trim();
            product.Barcode = string.IsNullOrWhiteSpace(_barcodeEdit.Text) ? null : _barcodeEdit.Text.Trim();
            product.Price = string.IsNullOrWhiteSpace(_priceEdit.Text) ? 0m : decimal.Parse(_priceEdit.Text);
            product.StockQuantity = _isNew && !string.IsNullOrWhiteSpace(_stockEdit.Text)
                ? int.Parse(_stockEdit.Text)
                : product.StockQuantity;
            product.MinStockAlertLevel = string.IsNullOrWhiteSpace(_minStockEdit.Text)
                        ? null : int.TryParse(_minStockEdit.Text, out var minStock) ? minStock : (int?)null;
            product.ReorderPoint = string.IsNullOrWhiteSpace(_reorderPointEdit.Text)
                        ? null : int.TryParse(_reorderPointEdit.Text, out var reorder) ? reorder : (int?)null;
            product.MaxStockLevel = string.IsNullOrWhiteSpace(_maxStockEdit.Text)
                        ? null : int.TryParse(_maxStockEdit.Text, out var maxStock) ? maxStock : (int?)null;
            product.ShelfLifeDays = string.IsNullOrWhiteSpace(_shelfLifeEdit.Text)
                        ? null : int.TryParse(_shelfLifeEdit.Text, out var shelfLife) ? shelfLife : (int?)null;
            product.SerialTracked = _serialTrackedCheck.Checked;
            product.BatchTracked = _batchTrackedCheck.Checked;
            product.IsActive = _isActiveCheck.Checked;
        }

        private async Task<bool> IsSkuUniqueAsync(int excludeId, CancellationToken cancellationToken = default)
        {
            var all = await _productService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return !all.Any(p => p.Id != excludeId &&
                string.Equals(p.Sku, _skuEdit.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private async Task<bool> IsBarcodeUniqueAsync(int excludeId, CancellationToken cancellationToken = default)
        {
            var barcode = _barcodeEdit.Text.Trim();
            if (string.IsNullOrWhiteSpace(barcode)) return true;
            var all = await _productService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return !all.Any(p => p.Id != excludeId &&
                string.Equals(p.Barcode, barcode, StringComparison.OrdinalIgnoreCase));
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
}
