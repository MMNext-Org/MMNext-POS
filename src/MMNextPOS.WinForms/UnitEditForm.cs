using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class UnitEditForm : EditFormBase
    {
        private Unit _unit = null!;
        private bool _isNew = true;

        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeTextEdit _symbolEdit = null!;
        private NativeSpinEdit _displayOrderEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        public UnitEditForm() : this(new Unit()) { }

        public UnitEditForm(Unit unit)
        {
            _unit = unit ?? new Unit();
            _isNew = _unit.Id == 0;

            InitializeComponent();
            LoadEntityData(_unit);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Unit" : "Edit Unit";
            Size = new Size(500, 400);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 6,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 5; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Code
            mainLayout.Controls.Add(CreateLabel("Code *:"), 0, 0);
            _codeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, 1);

            // Symbol
            mainLayout.Controls.Add(CreateLabel("Symbol:"), 0, 2);
            _symbolEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 10 } };
            mainLayout.Controls.Add(_symbolEdit, 1, 2);

            // Display Order
            mainLayout.Controls.Add(CreateLabel("Display Order:"), 0, 3);
            _displayOrderEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 0, MaxValue = 9999 } };
            mainLayout.Controls.Add(_displayOrderEdit, 1, 3);

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 4);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 4);

            ContentPanel.Controls.Add(mainLayout);
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_codeEdit.Text))
                isValid = false;

            if (string.IsNullOrWhiteSpace(_nameEdit.Text))
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var unit = (Unit)entity;
            _codeEdit.Text = unit.Code;
            _nameEdit.Text = unit.Name;
            _symbolEdit.Text = unit.Symbol ?? string.Empty;
            _displayOrderEdit.Value = unit.DisplayOrder;
            _isActiveCheck.Checked = unit.IsActive;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var unit = (Unit)entity;
            unit.Code = _codeEdit.Text.Trim();
            unit.Name = _nameEdit.Text.Trim();
            unit.Symbol = string.IsNullOrWhiteSpace(_symbolEdit.Text) ? null : _symbolEdit.Text.Trim();
            unit.DisplayOrder = (int)_displayOrderEdit.Value;
            unit.IsActive = _isActiveCheck.Checked;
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
