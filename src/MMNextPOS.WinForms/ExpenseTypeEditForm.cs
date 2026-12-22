using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class ExpenseTypeEditForm : EditFormBase
    {
        private ExpenseType _expenseType = null!;
        private bool _isNew = true;

        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeMemoEdit _descriptionEdit = null!;
        private NativeSpinEdit _displayOrderEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        public ExpenseTypeEditForm() : this(new ExpenseType()) { }

        public ExpenseTypeEditForm(ExpenseType expenseType)
        {
            _expenseType = expenseType ?? new ExpenseType();
            _isNew = _expenseType.Id == 0;

            InitializeComponent();
            LoadEntityData(_expenseType);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Expense Type" : "Edit Expense Type";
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
            _codeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, 1);

            // Description
            mainLayout.Controls.Add(CreateLabel("Description:"), 0, 2);
            _descriptionEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_descriptionEdit, 1, 2);

            // Display Order
            mainLayout.Controls.Add(CreateLabel("Display Order:"), 0, 3);
            _displayOrderEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 0, MaxValue = 9999 } };
            mainLayout.Controls.Add(_displayOrderEdit, 1, 3);

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 4);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 4);

            Controls.Add(mainLayout);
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
            _expenseType = (ExpenseType)entity;
            _codeEdit.Text = _expenseType.Code;
            _nameEdit.Text = _expenseType.Name;
            _descriptionEdit.Text = _expenseType.Description ?? string.Empty;
            _displayOrderEdit.Value = _expenseType.DisplayOrder;
            _isActiveCheck.Checked = _expenseType.IsActive;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var expenseType = (ExpenseType)entity;
            expenseType.Code = _codeEdit.Text.Trim();
            expenseType.Name = _nameEdit.Text.Trim();
            expenseType.Description = string.IsNullOrWhiteSpace(_descriptionEdit.Text) ? null : _descriptionEdit.Text.Trim();
            expenseType.DisplayOrder = (int)_displayOrderEdit.Value;
            expenseType.IsActive = _isActiveCheck.Checked;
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
