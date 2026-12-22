using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class MenuRoleEditForm : EditFormBase
    {
        private MenuRole _menuRole = null!;
        private bool _isNew = true;

        private NativeTextEdit _menuCodeEdit = null!;
        private NativeCheckEdit _canViewCheck = null!;
        private NativeCheckEdit _canCreateCheck = null!;
        private NativeCheckEdit _canEditCheck = null!;
        private NativeCheckEdit _canDeleteCheck = null!;

        public MenuRoleEditForm() : this(new MenuRole()) { }

        public MenuRoleEditForm(MenuRole menuRole)
        {
            _menuRole = menuRole ?? new MenuRole();
            _isNew = _menuRole.Id == 0;

            InitializeComponent();
            LoadEntityData(_menuRole);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Menu Role" : "Edit Menu Role";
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

            // Menu Code
            mainLayout.Controls.Add(CreateLabel("Menu Code *:"), 0, 0);
            _menuCodeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _menuCodeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_menuCodeEdit, 1, 0);

            // Permissions
            mainLayout.Controls.Add(CreateLabel("Can View:"), 0, 1);
            _canViewCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_canViewCheck, 1, 1);

            mainLayout.Controls.Add(CreateLabel("Can Create:"), 0, 2);
            _canCreateCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_canCreateCheck, 1, 2);

            mainLayout.Controls.Add(CreateLabel("Can Edit:"), 0, 3);
            _canEditCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_canEditCheck, 1, 3);

            mainLayout.Controls.Add(CreateLabel("Can Delete:"), 0, 4);
            _canDeleteCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_canDeleteCheck, 1, 4);

            Controls.Add(mainLayout);
        }

        protected override bool ValidateForm()
        {
            bool isValid = !string.IsNullOrWhiteSpace(_menuCodeEdit.Text);
            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var menuRole = (MenuRole)entity;
            _menuCodeEdit.Text = menuRole.MenuCode;
            _canViewCheck.Checked = menuRole.CanView;
            _canCreateCheck.Checked = menuRole.CanCreate;
            _canEditCheck.Checked = menuRole.CanEdit;
            _canDeleteCheck.Checked = menuRole.CanDelete;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var menuRole = (MenuRole)entity;
            menuRole.MenuCode = _menuCodeEdit.Text.Trim();
            menuRole.CanView = _canViewCheck.Checked;
            menuRole.CanCreate = _canCreateCheck.Checked;
            menuRole.CanEdit = _canEditCheck.Checked;
            menuRole.CanDelete = _canDeleteCheck.Checked;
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
