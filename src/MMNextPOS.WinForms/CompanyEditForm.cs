using System;
using System.Drawing;
using System.Linq;
using System.Net.Mail;
using System.Windows.Forms;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    public partial class CompanyEditForm : EditFormBase
    {
        private Company _company = null!;
        private bool _isNew = true;

        private NativeTextEdit _codeEdit = null!;
        private NativeTextEdit _nameEdit = null!;
        private NativeTextEdit _regNumberEdit = null!;
        private NativeTextEdit _taxIdEdit = null!;
        private NativeMemoEdit _addressEdit = null!;
        private NativeTextEdit _cityEdit = null!;
        private NativeTextEdit _countryEdit = null!;
        private NativeTextEdit _phoneEdit = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeTextEdit _websiteEdit = null!;
        private NativeTextEdit _logoPathEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;
        private NativeComboBoxEdit _searchMethodCombo = null!;

        public CompanyEditForm() : this(new Company()) { }

        public CompanyEditForm(Company company)
        {
            _company = company ?? new Company();
            _isNew = _company.Id == 0;

            InitializeComponent();
            LoadEntityData(_company);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Company" : "Edit Company";
            Size = new Size(600, 650);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 13,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            for (int i = 0; i < 13; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Code
            mainLayout.Controls.Add(CreateLabel("Code *:"), 0, 0);
            _codeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _codeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_codeEdit, 1, 0);

            // Name
            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, 1);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 150 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, 1);

            // Registration Number
            mainLayout.Controls.Add(CreateLabel("Reg. Number:"), 0, 2);
            _regNumberEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            mainLayout.Controls.Add(_regNumberEdit, 1, 2);

            // Tax ID
            mainLayout.Controls.Add(CreateLabel("Tax ID:"), 0, 3);
            _taxIdEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 50 } };
            mainLayout.Controls.Add(_taxIdEdit, 1, 3);

            // Address
            mainLayout.Controls.Add(CreateLabel("Address:"), 0, 4);
            _addressEdit = new NativeMemoEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_addressEdit, 1, 4);

            // City
            mainLayout.Controls.Add(CreateLabel("City:"), 0, 5);
            _cityEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            mainLayout.Controls.Add(_cityEdit, 1, 5);

            // Country
            mainLayout.Controls.Add(CreateLabel("Country:"), 0, 6);
            _countryEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            mainLayout.Controls.Add(_countryEdit, 1, 6);

            // Phone
            mainLayout.Controls.Add(CreateLabel("Phone:"), 0, 7);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            _phoneEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_phoneEdit, 1, 7);

            // Email
            mainLayout.Controls.Add(CreateLabel("Email:"), 0, 8);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _emailEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_emailEdit, 1, 8);

            // Website
            mainLayout.Controls.Add(CreateLabel("Website:"), 0, 9);
            _websiteEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _websiteEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_websiteEdit, 1, 9);

            // Logo Path
            mainLayout.Controls.Add(CreateLabel("Logo Path:"), 0, 10);
            _logoPathEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_logoPathEdit, 1, 10);

            // Is Active
            mainLayout.Controls.Add(CreateLabel("Active:"), 0, 11);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill, Properties = { ValueChecked = "true", ValueUnchecked = "false" } };
            mainLayout.Controls.Add(_isActiveCheck, 1, 11);

            // Search Method
            mainLayout.Controls.Add(CreateLabel("Search Method:"), 0, 12);
            _searchMethodCombo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            _searchMethodCombo.Properties.Items.AddRange(new[] { "Contains", "StartsWith" });
            _searchMethodCombo.SelectedIndexChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_searchMethodCombo, 1, 12);

            ContentPanel.Controls.Add(mainLayout);
        }

        protected override bool ValidateForm()
        {
            bool isValid = true;

            // Code is a lookup key elsewhere: no embedded whitespace.
            if (string.IsNullOrWhiteSpace(_codeEdit.Text) ||
                _codeEdit.Text.Trim().Any(char.IsWhiteSpace))
                isValid = false;

            if (string.IsNullOrWhiteSpace(_nameEdit.Text))
                isValid = false;

            var email = _emailEdit.Text.Trim();
            if (email.Length > 0 &&
                (!MailAddress.TryCreate(email, out var parsed) ||
                 !string.Equals(parsed.Address, email, StringComparison.OrdinalIgnoreCase)))
                isValid = false;

            var phone = _phoneEdit.Text.Trim();
            if (phone.Length > 0 &&
                phone.Any(c => !char.IsDigit(c) && c != '+' && c != '-' && c != ' ' && c != '(' && c != ')'))
                isValid = false;

            var website = _websiteEdit.Text.Trim();
            if (website.Length > 0 && !IsValidWebsite(website))
                isValid = false;

            _okButton.Enabled = isValid;
            return isValid;
        }

        private static bool IsValidWebsite(string website)
        {
            if (website.Any(char.IsWhiteSpace))
                return false;
            if (website.Contains("://"))
                return Uri.TryCreate(website, UriKind.Absolute, out var uri) &&
                       (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                       uri.Host.Contains('.');
            // Bare domain such as www.example.com.
            return website.Contains('.') &&
                   Uri.TryCreate("https://" + website, UriKind.Absolute, out var bare) &&
                   bare.Host.Contains('.');
        }

        public override void LoadEntityData(object entity)
        {
            if (entity is not Company company)
                throw new ArgumentException("Expected a Company.", nameof(entity));
            // The list page resolves this form from DI (new-company state)
            // and then loads the row to edit: adopt that entity so the
            // title and new/edit state match what is actually edited.
            _company = company;
            _isNew = company.Id == 0;
            Text = _isNew ? "New Company" : "Edit Company";
            _codeEdit.Text = company.Code ?? string.Empty;
            _nameEdit.Text = company.Name ?? string.Empty;
            _regNumberEdit.Text = company.RegistrationNumber ?? string.Empty;
            _taxIdEdit.Text = company.TaxId ?? string.Empty;
            _addressEdit.Text = company.Address ?? string.Empty;
            _cityEdit.Text = company.City ?? string.Empty;
            _countryEdit.Text = company.Country ?? string.Empty;
            _phoneEdit.Text = company.Phone ?? string.Empty;
            _emailEdit.Text = company.Email ?? string.Empty;
            _websiteEdit.Text = company.Website ?? string.Empty;
            _logoPathEdit.Text = company.LogoPath ?? string.Empty;
            _isActiveCheck.Checked = company.IsActive;
            // Select by index: an unknown stored value must not leave the
            // combo blank and silently save an empty search method.
            _searchMethodCombo.SelectedIndex =
                string.Equals(company.SearchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase)
                    ? 1
                    : 0;

            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            if (entity is not Company company)
                throw new ArgumentException("Expected a Company.", nameof(entity));
            company.Code = _codeEdit.Text.Trim();
            company.Name = _nameEdit.Text.Trim();
            company.RegistrationNumber = string.IsNullOrWhiteSpace(_regNumberEdit.Text) ? null : _regNumberEdit.Text.Trim();
            company.TaxId = string.IsNullOrWhiteSpace(_taxIdEdit.Text) ? null : _taxIdEdit.Text.Trim();
            company.Address = string.IsNullOrWhiteSpace(_addressEdit.Text) ? null : _addressEdit.Text.Trim();
            company.City = string.IsNullOrWhiteSpace(_cityEdit.Text) ? null : _cityEdit.Text.Trim();
            company.Country = string.IsNullOrWhiteSpace(_countryEdit.Text) ? null : _countryEdit.Text.Trim();
            company.Phone = string.IsNullOrWhiteSpace(_phoneEdit.Text) ? null : _phoneEdit.Text.Trim();
            company.Email = string.IsNullOrWhiteSpace(_emailEdit.Text) ? null : _emailEdit.Text.Trim();
            company.Website = string.IsNullOrWhiteSpace(_websiteEdit.Text) ? null : _websiteEdit.Text.Trim();
            company.LogoPath = string.IsNullOrWhiteSpace(_logoPathEdit.Text) ? null : _logoPathEdit.Text.Trim();
            company.IsActive = _isActiveCheck.Checked;
            company.SearchMethod = _searchMethodCombo.SelectedIndex == 1 ? "StartsWith" : "Contains";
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
