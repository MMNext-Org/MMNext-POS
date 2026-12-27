using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    public partial class CustomerEditForm : EditFormBase
    {
        private Customer _customer = null!;
        private bool _isNew = true;

        // Tab pages
        private TabPage? _generalTab;
        private TabPage? _addressTab;
        private TabPage? _contactTab;
        private TabPage? _historyTab;
        private TabControl? _tabControl;

        // General tab controls
        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        // Address tab controls
        private NativeMemoEdit _addressEdit = null!;

        // Contact tab controls
        private NativeTextEdit _phoneEdit = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeTextEdit _customerTypeEdit = null!;

        // History tab controls
        private DataGridView _historyGrid = null!;
        private NativeLabel _historyTotalLabel = null!;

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
            _tabControl = new TabControl
            {
                Dock = DockStyle.Fill,
                Location = new Point(0, 0)
            };

            _tabControl.TabPages.Add(_generalTab = new TabPage { Text = "General" });
            _tabControl.TabPages.Add(_addressTab = new TabPage { Text = "Address" });
            _tabControl.TabPages.Add(_contactTab = new TabPage { Text = "Contact" });
            _tabControl.TabPages.Add(_historyTab = new TabPage { Text = "History" });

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
            _codeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            generalLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            generalLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 150 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            generalLayout.Controls.Add(_nameEdit, 1, 1);

            // Is Active
            generalLayout.Controls.Add(CreateLabel("Active:"), 0, 2);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            generalLayout.Controls.Add(_isActiveCheck, 1, 2);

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
            _addressEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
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
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            contactLayout.Controls.Add(_phoneEdit, 1, 0);

            // Email
            contactLayout.Controls.Add(CreateLabel("Email:"), 0, 1);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            contactLayout.Controls.Add(_emailEdit, 1, 1);

            // Customer Type
            contactLayout.Controls.Add(CreateLabel("Customer Type:"), 0, 2);
            _customerTypeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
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
            _historyGrid = NativeGridHelper.CreateListGrid();
            historyLayout.Controls.Add(_historyGrid, 0, 0);

            // History total
            _historyTotalLabel = new NativeLabel
            {
                Text = "No sales history.",
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
            historyLayout.Controls.Add(_historyTotalLabel, 0, 1);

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
                _historyTotalLabel.Text = FormLocalizer.TranslateMessage("No sales history.");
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

                _historyGrid?.BeginInvoke(new Action(() =>
                {
                    NativeGridHelper.BindAutoColumns(_historyGrid, historyData,
                        "SubTotal", "DiscountAmount", "TaxAmount", "TotalAmount", "PaidAmount");

                    void SetCaption(string name, string caption)
                    {
                        if (_historyGrid.Columns[name] is { } column)
                            column.HeaderText = caption;
                    }

                    SetCaption("Id", "ID");
                    SetCaption("InvoiceNo", "Invoice No.");
                    SetCaption("SaleDate", "Date");
                    SetCaption("Status", "Status");
                    SetCaption("SubTotal", "Subtotal");
                    SetCaption("DiscountAmount", "Discount");
                    SetCaption("TaxAmount", "Tax");
                    SetCaption("TotalAmount", "Total");
                    SetCaption("PaidAmount", "Paid");
                    SetCaption("PaymentMethod", "Method");

                    var totalSales = sales.Sum(s => s.TotalAmount);
                    _historyTotalLabel.Text = $"Total Sales: {totalSales:C2} ({sales.Count} sale{(sales.Count == 1 ? "" : "s")})";
                }));
            }
            catch (Exception ex)
            {
                _historyGrid?.BeginInvoke(new Action(() =>
                {
                    _historyTotalLabel.Text = FormLocalizer.TranslateMessage($"Error loading history: {ex.Message}");
                }));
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
