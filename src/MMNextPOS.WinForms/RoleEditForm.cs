using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class RoleEditForm : EditFormBase
    {
        // Built-in role codes the shell navigation and POS permission
        // gates compare against: renaming or deactivating one would
        // silently lock every user holding it out of their menus.
        private static readonly string[] SystemRoleCodes =
            { "Admin", "Manager", "Cashier", "Warehouse" };

        private Role _role = null!;
        private bool _isNew = true;
        private string _originalCode = string.Empty;

        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeMemoEdit _descriptionEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        public RoleEditForm() : this(new Role()) { }

        public RoleEditForm(Role role)
        {
            _role = role ?? new Role();
            _isNew = _role.Id == 0;

            InitializeComponent();
            LoadEntityData(_role);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Role" : "Edit Role";
            Size = new Size(500, 400);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 5,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 4; i++)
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

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 3);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            _isActiveCheck.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_isActiveCheck, 1, 3);

            ContentPanel.Controls.Add(mainLayout);
        }

        private bool IsSystemRole =>
            SystemRoleCodes.Contains(_originalCode, StringComparer.OrdinalIgnoreCase);

        protected override bool ValidateForm()
        {
            bool isValid = true;

            // Code is compared as a key by the role gates: no whitespace.
            if (string.IsNullOrWhiteSpace(_codeEdit.Text) ||
                _codeEdit.Text.Trim().Any(char.IsWhiteSpace))
                isValid = false;

            // A built-in role keeps its code and stays active.
            if (IsSystemRole &&
                (!string.Equals(_codeEdit.Text.Trim(), _originalCode, StringComparison.OrdinalIgnoreCase) ||
                 !_isActiveCheck.Checked))
                isValid = false;

            if (string.IsNullOrWhiteSpace(_nameEdit.Text))
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            if (entity is not Role role)
                throw new ArgumentException("Expected a Role.", nameof(entity));
            // Resolved from DI in new-role state, then loaded with the
            // row to edit: adopt it so title/state match the edit.
            _role = role;
            _isNew = role.Id == 0;
            _originalCode = role.Code ?? string.Empty;
            Text = _isNew ? "New Role" : "Edit Role";
            _codeEdit.Text = role.Code ?? string.Empty;
            _nameEdit.Text = role.Name ?? string.Empty;
            _descriptionEdit.Text = role.Description ?? string.Empty;
            _isActiveCheck.Checked = role.IsActive;

            // Lock the fields that would break the role gates.
            _codeEdit.Enabled = !IsSystemRole;
            _isActiveCheck.Enabled = !IsSystemRole;
            _isActiveCheck.Checked = IsSystemRole || role.IsActive;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            if (entity is not Role role)
                throw new ArgumentException("Expected a Role.", nameof(entity));
            role.Code = IsSystemRole ? _originalCode : _codeEdit.Text.Trim();
            role.Name = _nameEdit.Text.Trim();
            role.Description = string.IsNullOrWhiteSpace(_descriptionEdit.Text) ? null : _descriptionEdit.Text.Trim();
            role.IsActive = IsSystemRole || _isActiveCheck.Checked;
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
