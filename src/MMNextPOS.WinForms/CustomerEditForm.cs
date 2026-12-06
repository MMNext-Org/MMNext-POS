using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.XtraEditors.Controls;
using DevExpress.XtraGrid;
using DevExpress.XtraGrid.Columns;
using DevExpress.XtraGrid.Views.Grid;
using DevExpress.XtraTab;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class CustomerEditForm : EditFormBase
    {
        private Customer _customer = null!;
        private bool _isNew = true;

        // Tab pages
        private XtraTabPage? _generalTab;
        private XtraTabPage? _addressTab;
        private XtraTabPage? _contactTab;
        private XtraTabPage? _historyTab;
        private XtraTabControl? _tabControl;

        // General tab controls
        private TextEdit _codeEdit = null!;
        private TextEdit _nameEdit = null!;
        private CheckEdit _isActiveCheck = null!;

        // Address tab controls
        private MemoEdit _addressEdit = null!;

        // Contact tab controls
        private TextEdit _phoneEdit = null!;
        private TextEdit _emailEdit = null!;
        private TextEdit _customerTypeEdit = null!;

        // History tab controls
        private GridControl _historyGrid = null!;
        private GridView _historyView = null!;
        private LabelControl _historyTotalLabel = null!;

        public ISalesService? SalesService { get; set; }

        public CustomerEditForm() : this(new Customer()) { }

        public CustomerEditForm(Customer customer)
        {
            _customer = customer ?? new Customer();
            _isNew = _customer.Id == 0;

            InitializeComponent();
            LoadEntityData(_customer);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Customer" : "Edit Customer";
            Size = new Size(700, 550);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            // Tab control
            _tabControl = new XtraTabControl
            {
                Dock = DockStyle.Fill,
                Location = new Point(0, 0)
            };

            _tabControl.TabPages.Add(_generalTab = new XtraTabPage { Text = "General" });
            _tabControl.TabPages.Add(_addressTab = new XtraTabPage { Text = "Address" });
            _tabControl.TabPages.Add(_contactTab = new XtraTabPage { Text = "Contact" });
            _tabControl.TabPages.Add(_historyTab = new XtraTabPage { Text = "History" });

            Controls.Add(_tabControl);

            // --- GENERAL TAB ---
            var generalLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(20)
            };
            generalLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            generalLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 3; i++)
                generalLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            generalLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            _generalTab.Controls.Add(generalLayout);

            // Code
            generalLayout.Controls.Add(CreateLabel("Code *:"), 0, 0);
            _codeEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            generalLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            generalLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 150 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            generalLayout.Controls.Add(_nameEdit, 1, 1);

            // Is Active
            generalLayout.Controls.Add(CreateLabel("Active:"), 0, 2);
            _isActiveCheck = new CheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            generalLayout.Controls.Add(_isActiveCheck, 1, 2);

            _tabControl.TabPages.Add(_generalTab);

            // --- ADDRESS TAB ---
            var addressLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 2,
                Padding = new Padding(20)
            };
            addressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            addressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            addressLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 200));
            addressLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Address
            addressLayout.Controls.Add(CreateLabel("Address:"), 0, 0);
            _addressEdit = new MemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            addressLayout.Controls.Add(_addressEdit, 1, 0);

            _addressTab.Controls.Add(addressLayout);

            // --- CONTACT TAB ---
            var contactLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(20)
            };
            contactLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            contactLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 3; i++)
                contactLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            contactLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Phone
            contactLayout.Controls.Add(CreateLabel("Phone:"), 0, 0);
            _phoneEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            contactLayout.Controls.Add(_phoneEdit, 1, 0);

            // Email
            contactLayout.Controls.Add(CreateLabel("Email:"), 0, 1);
            _emailEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            contactLayout.Controls.Add(_emailEdit, 1, 1);

            // Customer Type
            contactLayout.Controls.Add(CreateLabel("Customer Type:"), 0, 2);
            _customerTypeEdit = new TextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            contactLayout.Controls.Add(_customerTypeEdit, 1, 2);

            _contactTab.Controls.Add(contactLayout);

            // --- HISTORY TAB ---
            var historyLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(10)
            };
            historyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            historyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            historyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));

            _historyTab.Controls.Add(historyLayout);

            // History grid
            _historyGrid = new GridControl { Dock = DockStyle.Fill };
            _historyView = new GridView(_historyGrid) { OptionsSelection = { MultiSelect = false }, OptionsView = { ShowGroupPanel = false } };
            _historyGrid.MainView = _historyView;
            _historyGrid.ViewCollection.Add(_historyView);
            historyLayout.Controls.Add(_historyGrid, 0, 0);

            // History total
            _historyTotalLabel = new LabelControl
            {
                Text = "No sales history.",
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = DevExpress.Utils.HorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
            historyLayout.Controls.Add(_historyTotalLabel, 0, 1);

            _tabControl.TabPages.Add(_historyTab);

            // Tab control already added to Controls
            ContentPanel.Controls.Add(_tabControl);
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
            var customer = (Customer)entity;
            _codeEdit.Text = customer.Code;
            _nameEdit.Text = customer.Name;
            _addressEdit.Text = customer.Address ?? string.Empty;
            _phoneEdit.Text = customer.Phone ?? string.Empty;
            _emailEdit.Text = customer.Email ?? string.Empty;
            _customerTypeEdit.Text = customer.CustomerType ?? string.Empty;
            _isActiveCheck.Checked = customer.IsActive;

            ValidateForm();

            // Load sales history if service is available
            if (SalesService != null && customer.Id > 0)
            {
                _ = LoadSalesHistoryAsync(customer.Id, CancellationToken.None);
            }
            else
            {
                _historyGrid.DataSource = null;
                _historyTotalLabel.Text = "No sales history.";
            }
        }

        private async Task LoadSalesHistoryAsync(int customerId, CancellationToken cancellationToken)
        {
            try
            {
                if (SalesService == null) return;

                var sales = await SalesService.GetAllAsync(
                    customerId: customerId,
                    cancellationToken: cancellationToken);

                var historyData = sales.Select(s => new
                {
                    s.Id,
                    InvoiceNo = s.InvoiceNo ?? $"Sale #{s.Id}",
                    SaleDate = s.SaleDate.ToString("yyyy-MM-dd"),
                    Status = s.Status ?? "Draft",
                    SubTotal = s.SubTotal,
                    DiscountAmount = s.DiscountAmount,
                    TaxAmount = s.TaxAmount,
                    TotalAmount = s.TotalAmount,
                    PaidAmount = s.PaidAmount,
                    PaymentMethod = s.PaymentMethod ?? "Cash"
                }).ToList();

                _historyGrid?.BeginInvoke(() =>
                {
                    _historyGrid.DataSource = historyData;
                    _historyView.PopulateColumns();

                    if (_historyView.Columns["Id"] != null)
                        _historyView.Columns["Id"].Caption = "ID";
                    if (_historyView.Columns["InvoiceNo"] != null)
                        _historyView.Columns["InvoiceNo"].Caption = "Invoice No.";
                    if (_historyView.Columns["SaleDate"] != null)
                        _historyView.Columns["SaleDate"].Caption = "Date";
                    if (_historyView.Columns["Status"] != null)
                        _historyView.Columns["Status"].Caption = "Status";
                    if (_historyView.Columns["SubTotal"] != null)
                        _historyView.Columns["SubTotal"].Caption = "Subtotal";
                    if (_historyView.Columns["DiscountAmount"] != null)
                        _historyView.Columns["DiscountAmount"].Caption = "Discount";
                    if (_historyView.Columns["TaxAmount"] != null)
                        _historyView.Columns["TaxAmount"].Caption = "Tax";
                    if (_historyView.Columns["TotalAmount"] != null)
                        _historyView.Columns["TotalAmount"].Caption = "Total";
                    if (_historyView.Columns["PaidAmount"] != null)
                        _historyView.Columns["PaidAmount"].Caption = "Paid";
                    if (_historyView.Columns["PaymentMethod"] != null)
                        _historyView.Columns["PaymentMethod"].Caption = "Method";

                    var totalSales = sales.Sum(s => s.TotalAmount);
                    _historyTotalLabel.Text = $"Total Sales: {totalSales:C2} ({sales.Count} sale{(sales.Count == 1 ? "" : "s")})";
                });
            }
            catch (Exception ex)
            {
                _historyGrid?.BeginInvoke(() =>
                {
                    _historyTotalLabel.Text = $"Error loading history: {ex.Message}";
                });
            }
        }

        public override void SaveEntityData(object entity)
        {
            var customer = (Customer)entity;
            customer.Code = _codeEdit.Text.Trim();
            customer.Name = _nameEdit.Text.Trim();
            customer.Address = string.IsNullOrWhiteSpace(_addressEdit.Text) ? null : _addressEdit.Text.Trim();
            customer.Phone = string.IsNullOrWhiteSpace(_phoneEdit.Text) ? null : _phoneEdit.Text.Trim();
            customer.Email = string.IsNullOrWhiteSpace(_emailEdit.Text) ? null : _emailEdit.Text.Trim();
            customer.CustomerType = string.IsNullOrWhiteSpace(_customerTypeEdit.Text) ? null : _customerTypeEdit.Text.Trim();
            customer.IsActive = _isActiveCheck.Checked;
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
