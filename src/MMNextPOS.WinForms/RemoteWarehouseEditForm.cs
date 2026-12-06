using System.Drawing;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class RemoteWarehouseEditForm : EditFormBase
    {
        private RemoteWarehouse _warehouse = null!;
        private bool _isNew = true;

        private TextEdit _codeEdit = null!;
        private TextEdit _nameEdit = null!;
        private TextEdit _apiUrlEdit = null!;
        private TextEdit _apiKeyEdit = null!;
        private CheckEdit _isActiveCheck = null!;

        public RemoteWarehouseEditForm() : this(new RemoteWarehouse()) { }

        public RemoteWarehouseEditForm(RemoteWarehouse warehouse)
        {
            _warehouse = warehouse ?? new RemoteWarehouse();
            _isNew = _warehouse.Id == 0;

            InitializeComponent();
            LoadEntityData(_warehouse);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Remote Warehouse" : "Edit Remote Warehouse";
            Size = new Size(600, 450);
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
            _codeEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, 1);

            // API URL
            mainLayout.Controls.Add(CreateLabel("API URL:"), 0, 2);
            _apiUrlEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_apiUrlEdit, 1, 2);

            // API Key
            mainLayout.Controls.Add(CreateLabel("API Key:"), 0, 3);
            _apiKeyEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            mainLayout.Controls.Add(_apiKeyEdit, 1, 3);

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 4);
            _isActiveCheck = new CheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 4);

            ContentPanel.Controls.Add(mainLayout);
        }

        protected override bool ValidateForm()
        {
            bool isValid = !string.IsNullOrWhiteSpace(_codeEdit.Text) && !string.IsNullOrWhiteSpace(_nameEdit.Text);
            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var warehouse = (RemoteWarehouse)entity;
            _codeEdit.Text = warehouse.Code;
            _nameEdit.Text = warehouse.Name;
            _apiUrlEdit.Text = warehouse.ApiUrl;
            _apiKeyEdit.Text = warehouse.ApiKey ?? string.Empty;
            _isActiveCheck.Checked = warehouse.IsActive;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var warehouse = (RemoteWarehouse)entity;
            warehouse.Code = _codeEdit.Text.Trim();
            warehouse.Name = _nameEdit.Text.Trim();
            warehouse.ApiUrl = _apiUrlEdit.Text.Trim();
            warehouse.ApiKey = string.IsNullOrWhiteSpace(_apiKeyEdit.Text) ? null : _apiKeyEdit.Text.Trim();
            warehouse.IsActive = _isActiveCheck.Checked;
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
}
