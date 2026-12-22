using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Edit form for dashboard widgets (name, type, data source, sizing and visibility).
    /// </summary>
    public partial class DashboardWidgetEditForm : EditFormBase
    {
        private DashboardWidget _widget = null!;
        private bool _isNew = true;

        private NativeTextEdit _nameEdit = null!;
        private NativeTextEdit _displayNameEdit = null!;
        private NativeComboBoxEdit _widgetTypeEdit = null!;
        private NativeComboBoxEdit _dataSourceEdit = null!;
        private NativeComboBoxEdit _timeRangeEdit = null!;
        private NativeComboBoxEdit _sizeEdit = null!;
        private NativeSpinEdit _displayOrderEdit = null!;
        private NativeSpinEdit _widthEdit = null!;
        private NativeSpinEdit _heightEdit = null!;
        private NativeSpinEdit _maxRecordsEdit = null!;
        private NativeCheckEdit _isVisibleCheck = null!;
        private NativeCheckEdit _isEnabledCheck = null!;

        public DashboardWidgetEditForm() : this(new DashboardWidget()) { }

        public DashboardWidgetEditForm(DashboardWidget widget)
        {
            _widget = widget ?? new DashboardWidget();
            _isNew = _widget.Id == 0;

            InitializeComponent();
            LoadEntityData(_widget);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Dashboard Widget" : "Edit Dashboard Widget";
            Size = new Size(520, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 11,
                Padding = new Padding(16)
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 10; i++)
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            layout.Controls.Add(CreateLabel("Name *:"), 0, 0);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            layout.Controls.Add(_nameEdit, 1, 0);

            layout.Controls.Add(CreateLabel("Display Name:"), 0, 1);
            _displayNameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            layout.Controls.Add(_displayNameEdit, 1, 1);

            layout.Controls.Add(CreateLabel("Widget Type *:"), 0, 2);
            _widgetTypeEdit = CreateComboBox(new[] { "KPI", "Chart", "Grid", "List", "Gauge", "Progress", "Table" });
            layout.Controls.Add(_widgetTypeEdit, 1, 2);

            layout.Controls.Add(CreateLabel("Data Source *:"), 0, 3);
            _dataSourceEdit = CreateComboBox(new[]
            {
                "Sales", "Inventory", "Customers", "Expenses", "Purchases", "Outstanding", "CashFlow", "ProfitLoss"
            });
            layout.Controls.Add(_dataSourceEdit, 1, 3);

            layout.Controls.Add(CreateLabel("Time Range:"), 0, 4);
            _timeRangeEdit = CreateComboBox(new[]
            {
                "Today", "Last7Days", "Last30Days", "ThisMonth", "LastMonth", "ThisQuarter", "ThisYear", "Custom"
            });
            layout.Controls.Add(_timeRangeEdit, 1, 4);

            layout.Controls.Add(CreateLabel("Size:"), 0, 5);
            _sizeEdit = CreateComboBox(new[] { "Small", "Medium", "Large", "FullWidth" });
            layout.Controls.Add(_sizeEdit, 1, 5);

            layout.Controls.Add(CreateLabel("Display Order:"), 0, 6);
            _displayOrderEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 0, MaxValue = 999 } };
            layout.Controls.Add(_displayOrderEdit, 1, 6);

            layout.Controls.Add(CreateLabel("Grid Width (1-12):"), 0, 7);
            _widthEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 12 } };
            layout.Controls.Add(_widthEdit, 1, 7);

            layout.Controls.Add(CreateLabel("Grid Height:"), 0, 8);
            _heightEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 24 } };
            layout.Controls.Add(_heightEdit, 1, 8);

            layout.Controls.Add(CreateLabel("Max Records:"), 0, 9);
            _maxRecordsEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 1000 } };
            layout.Controls.Add(_maxRecordsEdit, 1, 9);

            layout.Controls.Add(CreateLabel("Visible:"), 0, 10);
            _isVisibleCheck = new NativeCheckEdit { Dock = DockStyle.Fill };
            layout.Controls.Add(_isVisibleCheck, 1, 10);

            ContentPanel.Controls.Add(layout);

            // Enabled flag lives in the free space of the last cell area
            _isEnabledCheck = new NativeCheckEdit { Text = "Enabled", Checked = true, Location = new Point(150, 440), Width = 100 };
            ContentPanel.Controls.Add(_isEnabledCheck);
        }

        private NativeComboBoxEdit CreateComboBox(string[] items)
        {
            var combo = new NativeComboBoxEdit { Dock = DockStyle.Fill };
            combo.Properties.Items.AddRange(items);
            return combo;
        }

        protected override bool ValidateForm()
        {
            var isValid = !string.IsNullOrWhiteSpace(_nameEdit.Text)
                          && !string.IsNullOrWhiteSpace(_widgetTypeEdit.Text)
                          && !string.IsNullOrWhiteSpace(_dataSourceEdit.Text);

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var w = (DashboardWidget)entity;
            _nameEdit.Text = w.Name;
            _displayNameEdit.Text = w.DisplayName ?? string.Empty;
            _widgetTypeEdit.Text = w.WidgetType;
            _dataSourceEdit.Text = w.DataSource;
            _timeRangeEdit.Text = string.IsNullOrEmpty(w.TimeRange) ? "Last30Days" : w.TimeRange;
            _sizeEdit.Text = string.IsNullOrEmpty(w.Size) ? "Medium" : w.Size;
            _displayOrderEdit.Value = w.DisplayOrder;
            _widthEdit.Value = w.Width;
            _heightEdit.Value = w.Height;
            _maxRecordsEdit.Value = w.MaxRecords;
            _isVisibleCheck.Checked = w.IsVisible;
            _isEnabledCheck.Checked = w.IsEnabled;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            var w = (DashboardWidget)entity;
            w.Name = _nameEdit.Text.Trim();
            w.DisplayName = string.IsNullOrWhiteSpace(_displayNameEdit.Text) ? null : _displayNameEdit.Text.Trim();
            w.WidgetType = _widgetTypeEdit.Text;
            w.DataSource = _dataSourceEdit.Text;
            w.TimeRange = _timeRangeEdit.Text;
            w.Size = _sizeEdit.Text;
            w.DisplayOrder = (int)_displayOrderEdit.Value;
            w.Width = (int)_widthEdit.Value;
            w.Height = (int)_heightEdit.Value;
            w.MaxRecords = (int)_maxRecordsEdit.Value;
            w.IsVisible = _isVisibleCheck.Checked;
            w.IsEnabled = _isEnabledCheck.Checked;
        }

        private NativeLabel CreateLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
            Padding = new Padding(0, 0, 10, 0)
        };
    }
}
