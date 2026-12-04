using System;
using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Edits catalog fields only; stock and inventory tracking settings are managed elsewhere.
    /// </summary>
    public sealed class ProductEditForm : EditFormBase
    {
        private readonly bool _isNew;
        private TextEdit _skuEdit = null!;
        private TextEdit _nameEdit = null!;
        private TextEdit _barcodeEdit = null!;
        private SpinEdit _priceEdit = null!;
        private CheckEdit _activeCheck = null!;
        private LabelControl _validationLabel = null!;

        public ProductEditForm(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);
            _isNew = product.Id == 0;

            Text = _isNew ? "New Product" : "Edit Product";
            Size = new Size(560, 450);
            MinimumSize = new Size(520, 420);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            InitializeEditor();
            LoadEntityData(product);
        }

        private void InitializeEditor()
        {
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 6,
                Padding = new Padding(20)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (var row = 0; row < 5; row++)
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));

            layout.Controls.Add(CreateLabel("SKU *:"), 0, 0);
            _skuEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _skuEdit.EditValueChanged += (_, _) => ValidateForm();
            layout.Controls.Add(_skuEdit, 1, 0);

            layout.Controls.Add(CreateLabel("Product name *:"), 0, 1);
            _nameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _nameEdit.EditValueChanged += (_, _) => ValidateForm();
            layout.Controls.Add(_nameEdit, 1, 1);

            layout.Controls.Add(CreateLabel("Barcode:"), 0, 2);
            _barcodeEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            layout.Controls.Add(_barcodeEdit, 1, 2);

            layout.Controls.Add(CreateLabel("Selling price *:"), 0, 3);
            _priceEdit = new SpinEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    MinValue = 0m,
                    MaxValue = 999999999999m,
                    IsFloatValue = true,
                    Increment = 0.01m,
                    Mask = { EditMask = "n2" }
                }
            };
            _priceEdit.EditValueChanged += (_, _) => ValidateForm();
            layout.Controls.Add(_priceEdit, 1, 3);

            layout.Controls.Add(CreateLabel("Active:"), 0, 4);
            _activeCheck = new CheckEdit
            {
                Dock = DockStyle.Left,
                Properties = { ValueChecked = "true", ValueUnchecked = "false" }
            };
            layout.Controls.Add(_activeCheck, 1, 4);

            _validationLabel = new LabelControl
            {
                Dock = DockStyle.Fill,
                AutoSizeMode = LabelAutoSizeMode.None,
                Appearance = { ForeColor = Color.Firebrick }
            };
            layout.Controls.Add(_validationLabel, 1, 5);

            Controls.Add(layout);
        }

        protected override bool ValidateForm()
        {
            var candidate = new Product
            {
                Sku = _skuEdit.Text,
                Name = _nameEdit.Text,
                Barcode = _barcodeEdit.Text,
                Price = _priceEdit.Value
            };
            var error = ProductCatalogRules.GetValidationError(candidate);
            _validationLabel.Text = error ?? string.Empty;
            _okButton.Enabled = error == null;
            return error == null;
        }

        public override void LoadEntityData(object entity)
        {
            if (entity is not Product product)
                throw new ArgumentException("A product is required.", nameof(entity));

            _skuEdit.Text = product.Sku;
            _nameEdit.Text = product.Name;
            _barcodeEdit.Text = product.Barcode ?? string.Empty;
            _priceEdit.Value = product.Price;
            _activeCheck.Checked = product.IsActive;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            if (entity is not Product product)
                throw new ArgumentException("A product is required.", nameof(entity));

            ProductCatalogRules.ApplyEditableFields(
                product,
                _skuEdit.Text,
                _nameEdit.Text,
                _barcodeEdit.Text,
                _priceEdit.Value,
                _activeCheck.Checked);
        }

        private static LabelControl CreateLabel(string text)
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
}
