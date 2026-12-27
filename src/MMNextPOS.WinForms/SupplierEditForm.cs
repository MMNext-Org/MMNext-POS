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
    public partial class SupplierEditForm : EditFormBase
    {
        private Supplier _supplier = null!;
        private bool _isNew = true;

        // Tab pages
        private TabPage? _generalTab;
        private TabPage? _addressTab;
        private TabPage? _contactTab;
        private TabPage? _financialTab;
        private TabPage? _historyTab;
        private TabControl? _tabControl;

        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeMemoEdit _addressEdit = null!;
        private NativeTextEdit _cityEdit = null!;
        private NativeTextEdit _countryEdit = null!;
        private NativeTextEdit _phoneEdit = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeTextEdit _contactPersonEdit = null!;
        private NativeTextEdit _taxIdEdit = null!;
        private NativeSpinEdit _creditLimitEdit = null!;
        private NativeSpinEdit _paymentTermDaysEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        // History tab controls
        private DataGridView _historyGrid = null!;
        private NativeLabel _historyTotalLabel = null!;

        public IPurchaseService? PurchaseService { get; set; }

        public SupplierEditForm() : this(new Supplier()) { }

        public SupplierEditForm(Supplier supplier)
        {
            _supplier = supplier ?? new Supplier();
            _isNew = _supplier.Id == 0;

            InitializeComponent();
            LoadEntityData(_supplier);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Supplier" : "Edit Supplier";
            Size = new Size(700, 600);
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
            _tabControl.TabPages.Add(_financialTab = new TabPage { Text = "Financial" });
            _tabControl.TabPages.Add(_historyTab = new TabPage { Text = "History" });

            Controls.Add(_tabControl);

            // --- GENERAL TAB ---
            var generalLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 6,
                Padding = new Padding(20)
            };
            generalLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            generalLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 5; i++)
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

            // Address
            generalLayout.Controls.Add(CreateLabel("Address:"), 0, 2);
            _addressEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            generalLayout.Controls.Add(_addressEdit, 1, 2);

            // Phone
            generalLayout.Controls.Add(CreateLabel("Phone:"), 0, 3);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            generalLayout.Controls.Add(_phoneEdit, 1, 3);

            // Email
            generalLayout.Controls.Add(CreateLabel("Email:"), 0, 4);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            generalLayout.Controls.Add(_emailEdit, 1, 4);

            // Contact Person
            generalLayout.Controls.Add(CreateLabel("Contact Person:"), 0, 4);
            _contactPersonEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            generalLayout.Controls.Add(_contactPersonEdit, 1, 4);

            // Is Active
            generalLayout.Controls.Add(CreateLabel("Active:"), 0, 5);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            generalLayout.Controls.Add(_isActiveCheck, 1, 5);

            // --- ADDRESS TAB ---
            var addressLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 4,
                Padding = new Padding(20)
            };
            addressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            addressLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 3; i++)
                addressLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            addressLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // City
            addressLayout.Controls.Add(CreateLabel("City:"), 0, 0);
            _cityEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            addressLayout.Controls.Add(_cityEdit, 1, 0);

            // Country
            addressLayout.Controls.Add(CreateLabel("Country:"), 0, 1);
            _countryEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            addressLayout.Controls.Add(_countryEdit, 1, 1);

            // Phone (secondary)
            addressLayout.Controls.Add(CreateLabel("Phone:"), 0, 2);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            addressLayout.Controls.Add(_phoneEdit, 1, 2);

            // Email (secondary)
            addressLayout.Controls.Add(CreateLabel("Email:"), 0, 3);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            addressLayout.Controls.Add(_emailEdit, 1, 3);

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

            // Contact Person
            contactLayout.Controls.Add(CreateLabel("Contact Person:"), 0, 0);
            _contactPersonEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            contactLayout.Controls.Add(_contactPersonEdit, 1, 0);

            // Contact Phone
            contactLayout.Controls.Add(CreateLabel("Phone:"), 0, 1);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            contactLayout.Controls.Add(_phoneEdit, 1, 1);

            // Email
            contactLayout.Controls.Add(CreateLabel("Email:"), 0, 2);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            contactLayout.Controls.Add(_emailEdit, 1, 2);

            // Tax ID
            contactLayout.Controls.Add(CreateLabel("Tax ID:"), 0, 3);
            _taxIdEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            contactLayout.Controls.Add(_taxIdEdit, 1, 3);

            // --- FINANCIAL TAB ---
            var financialLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 3,
                Padding = new Padding(20)
            };
            financialLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
            financialLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 3; i++)
                financialLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            financialLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Credit Limit
            financialLayout.Controls.Add(CreateLabel("Credit Limit:"), 0, 0);
            _creditLimitEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    AutoHeight = false,
                    MinValue = 0m,
                    MaxValue = 999999999m,
                    IsFloatValue = true,
                    Increment = 0.01m
                }
            };
            financialLayout.Controls.Add(_creditLimitEdit, 1, 0);

            // Payment Term Days
            financialLayout.Controls.Add(CreateLabel("Payment Terms (Days):"), 0, 1);
            _paymentTermDaysEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 0, MaxValue = 365 } };
            financialLayout.Controls.Add(_paymentTermDaysEdit, 1, 1);

            // Is Active
            financialLayout.Controls.Add(CreateLabel("Active:"), 0, 2);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            financialLayout.Controls.Add(_isActiveCheck, 1, 2);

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
                Text = "No purchase history.",
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
            historyLayout.Controls.Add(_historyTotalLabel, 0, 1);

            ContentPanel.Controls.Add(_tabControl);
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            if (string.IsNullOrWhiteSpace(_codeEdit.Text))
                return false;

            if (string.IsNullOrWhiteSpace(_nameEdit.Text))
                return false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            var supplier = (Supplier)entity;
            _codeEdit.Text = supplier.Code;
            _nameEdit.Text = supplier.Name;
            _addressEdit.Text = supplier.Address ?? string.Empty;
            _cityEdit.Text = supplier.City ?? string.Empty;
            _countryEdit.Text = supplier.Country ?? string.Empty;
            _phoneEdit.Text = supplier.Phone ?? string.Empty;
            _emailEdit.Text = supplier.Email ?? string.Empty;
            _contactPersonEdit.Text = supplier.ContactPerson ?? string.Empty;
            _taxIdEdit.Text = supplier.TaxId ?? string.Empty;
            _creditLimitEdit.Value = supplier.CreditLimit ?? 0m;
            _paymentTermDaysEdit.Value = supplier.PaymentTermDays;
            _isActiveCheck.Checked = supplier.IsActive;

            ValidateForm();

            // Load purchase history if service is available
            if (PurchaseService != null && supplier.Id > 0)
            {
                _ = LoadPurchaseHistoryAsync(supplier.Id, CancellationToken.None);
            }
            else
            {
                _historyGrid.DataSource = null;
                _historyTotalLabel.Text = FormLocalizer.TranslateMessage("No purchase history.");
            }
        }

        private async Task LoadPurchaseHistoryAsync(int supplierId, CancellationToken cancellationToken)
        {
            try
            {
                if (PurchaseService == null) return;

                var purchases = await PurchaseService.GetAllAsync(cancellationToken);
                var supplierPurchases = purchases.Where(p => p.SupplierId == supplierId).ToList();

                var historyData = supplierPurchases.Select(p => new
                {
                    p.Id,
                    InvoiceNo = p.InvoiceNo,
                    PurchaseDate = p.PurchaseDate.ToString("yyyy-MM-dd"),
                    Status = p.Status ?? "Active",
                    TotalAmount = p.TotalAmount,
                    DiscountAmount = p.DiscountAmount,
                    TaxAmount = p.TaxAmount,
                    NetAmount = p.NetAmount,
                    PaidAmount = p.PaidAmount,
                    LocationId = p.LocationId
                }).ToList();

                _historyGrid?.BeginInvoke(new Action(() =>
                {
                    NativeGridHelper.BindAutoColumns(_historyGrid, historyData,
                        "TotalAmount", "DiscountAmount", "TaxAmount", "NetAmount", "PaidAmount");

                    void SetCaption(string name, string caption)
                    {
                        if (_historyGrid.Columns[name] is { } column)
                            column.HeaderText = caption;
                    }

                    SetCaption("Id", "ID");
                    SetCaption("InvoiceNo", "Invoice No.");
                    SetCaption("PurchaseDate", "Date");
                    SetCaption("Status", "Status");
                    SetCaption("TotalAmount", "Total");
                    SetCaption("DiscountAmount", "Discount");
                    SetCaption("TaxAmount", "Tax");
                    SetCaption("NetAmount", "Net");
                    SetCaption("PaidAmount", "Paid");
                    SetCaption("LocationId", "Location ID");

                    var totalPurchases = supplierPurchases.Sum(p => p.TotalAmount);
                    _historyTotalLabel.Text = $"Total Purchases: {totalPurchases:C2} ({supplierPurchases.Count} purchase{(supplierPurchases.Count == 1 ? "" : "s")})";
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
            var supplier = (Supplier)entity;
            supplier.Code = _codeEdit.Text.Trim();
            supplier.Name = _nameEdit.Text.Trim();
            supplier.Address = string.IsNullOrWhiteSpace(_addressEdit.Text) ? null : _addressEdit.Text.Trim();
            supplier.City = string.IsNullOrWhiteSpace(_cityEdit.Text) ? null : _cityEdit.Text.Trim();
            supplier.Country = string.IsNullOrWhiteSpace(_countryEdit.Text) ? null : _countryEdit.Text.Trim();
            supplier.Phone = string.IsNullOrWhiteSpace(_phoneEdit.Text) ? null : _phoneEdit.Text.Trim();
            supplier.Email = string.IsNullOrWhiteSpace(_emailEdit.Text) ? null : _emailEdit.Text.Trim();
            supplier.ContactPerson = string.IsNullOrWhiteSpace(_contactPersonEdit.Text) ? null : _contactPersonEdit.Text.Trim();
            supplier.TaxId = string.IsNullOrWhiteSpace(_taxIdEdit.Text) ? null : _taxIdEdit.Text.Trim();
            supplier.CreditLimit = _creditLimitEdit.Value == 0 ? null : _creditLimitEdit.Value;
            supplier.PaymentTermDays = (int)_paymentTermDaysEdit.Value;
            supplier.IsActive = _isActiveCheck.Checked;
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
