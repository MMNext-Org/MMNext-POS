using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// First-run / re-activation screen for the product license. Captures
    /// company details, validates the key shape, and binds the current
    /// device in a single <see cref="ILicenseInfoService.ActivateAsync"/>
    /// call. Returns <see cref="DialogResult.OK"/> only when activation
    /// succeeds; <see cref="DialogResult.Cancel"/> otherwise.
    /// </summary>
    public partial class LicenseRegistrationForm : AsyncFormBase
    {
        private readonly ILicenseInfoService _licenseService;
        private readonly IDeviceFingerprintService _fingerprintService;

        private NativeLabel _titleLabel = null!;
        private NativeLabel _subtitleLabel = null!;
        private NativeLabel _statusLabel = null!;
        private NativeTextEdit _licenseKeyEdit = null!;
        private NativeTextEdit _companyEdit = null!;
        private NativeTextEdit _contactEdit = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeTextEdit _phoneEdit = null!;
        private NativeMemoEdit _addressEdit = null!;
        private NativeSpinEdit _maxUsersEdit = null!;
        private NativeSpinEdit _maxDevicesEdit = null!;
        private NativeSpinEdit _subscriptionDaysEdit = null!;
        private NativeTextEdit _fingerprintEdit = null!;
        private NativeButton _activateButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeButton _copyFingerprintButton = null!;

        private DeviceFingerprint _fingerprint;

        public LicenseRegistrationForm(
            ILicenseInfoService licenseService,
            IDeviceFingerprintService fingerprintService)
        {
            _licenseService = licenseService ?? throw new ArgumentNullException(nameof(licenseService));
            _fingerprintService = fingerprintService ?? throw new ArgumentNullException(nameof(fingerprintService));
            _fingerprint = fingerprintService.GetCurrent();

            InitializeComponent();
        }

        /// <summary>
        /// Optional pre-population from a prior <see cref="LicenseStatus"/>.
        /// Used by <c>Program.cs</c> to surface the reason the guard rejected
        /// the current install and to lock the form when cancellation is
        /// not an option (e.g. the app cannot run without a license).
        /// </summary>
        public void Prepopulate(LicenseStatus status)
        {
            if (status == null) return;

            if (status.Fingerprint != null)
            {
                _fingerprint = status.Fingerprint;
                _fingerprintEdit.Text = status.Fingerprint.Hash;
            }

            if (!status.IsValid)
            {
                ShowStatus(status.Message, isError: true);
            }

            // Pre-fill from the on-file license when we already have one
            // (re-activation flow after expiry / device wipe).
            if (status.License != null)
            {
                _companyEdit.Text = status.License.CompanyName;
                _contactEdit.Text = status.License.ContactPerson;
                _emailEdit.Text = status.License.Email;
                _phoneEdit.Text = status.License.Phone;
                _addressEdit.Text = status.License.Address;
                _maxUsersEdit.Value = status.License.MaxUsers;
                _maxDevicesEdit.Value = status.License.MaxDevices;
            }
        }

        private void InitializeComponent()
        {
            Text = "MMNext POS — License Registration";
            Size = new Size(640, 700);
            MinimumSize = new Size(640, 700);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            KeyPreview = true;

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 14, // Add 2 rows for title and subtitle
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            // Row 0: Title (spans both columns)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            // Row 1: Subtitle (spans both columns)
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
            // Rows 2-12: Form fields (11 rows)
            for (int i = 0; i < 11; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            // Row 13: Flexible spacer
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // Title banner (spans both columns)
            _titleLabel = new NativeLabel
            {
                Text = "Activate MMNext POS",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 14F, FontStyle.Bold, GraphicsUnit.Point)
            };
            _subtitleLabel = new NativeLabel
            {
                Text = "Enter your license key and company details. This device will be bound to the license.",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { ForeColor = Color.DimGray },
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_titleLabel, 0, 0);
            mainLayout.SetColumnSpan(_titleLabel, 2);
            mainLayout.Controls.Add(_subtitleLabel, 0, 1);
            mainLayout.SetColumnSpan(_subtitleLabel, 2);

            this.Controls.Add(mainLayout);

            // License Key
            mainLayout.Controls.Add(CreateLabel("License Key *:"), 0, 2);
            _licenseKeyEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Properties =
                {
                    MaxLength = 100,
                    CharacterCasing = System.Windows.Forms.CharacterCasing.Upper
                },
                Font = new Font("Consolas", 10F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _licenseKeyEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_licenseKeyEdit, 1, 2);

            // Company
            mainLayout.Controls.Add(CreateLabel("Company Name *:"), 0, 3);
            _companyEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 200 } };
            _companyEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_companyEdit, 1, 3);

            // Contact
            mainLayout.Controls.Add(CreateLabel("Contact Person:"), 0, 4);
            _contactEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            mainLayout.Controls.Add(_contactEdit, 1, 4);

            // Email
            mainLayout.Controls.Add(CreateLabel("Email:"), 0, 5);
            _emailEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            mainLayout.Controls.Add(_emailEdit, 1, 5);

            // Phone
            mainLayout.Controls.Add(CreateLabel("Phone:"), 0, 6);
            _phoneEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 20 } };
            mainLayout.Controls.Add(_phoneEdit, 1, 6);

            // Address
            mainLayout.Controls.Add(CreateLabel("Address:"), 0, 7);
            _addressEdit = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MaxLength = 300 }
            };
            mainLayout.Controls.Add(_addressEdit, 1, 7);

            // Max Users
            mainLayout.Controls.Add(CreateLabel("Max Users *:"), 0, 8);
            _maxUsersEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 500, Increment = 1 }
            };
            _maxUsersEdit.Value = 5;
            mainLayout.Controls.Add(_maxUsersEdit, 1, 8);

            // Max Devices
            mainLayout.Controls.Add(CreateLabel("Max Devices *:"), 0, 9);
            _maxDevicesEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 50, Increment = 1 }
            };
            _maxDevicesEdit.Value = 1;
            mainLayout.Controls.Add(_maxDevicesEdit, 1, 9);

            // Subscription Days
            mainLayout.Controls.Add(CreateLabel("Subscription Days *:"), 0, 10);
            _subscriptionDaysEdit = new NativeSpinEdit
            {
                Dock = DockStyle.Fill,
                Properties = { MinValue = 1, MaxValue = 3650, Increment = 30 }
            };
            _subscriptionDaysEdit.Value = 365;
            mainLayout.Controls.Add(_subscriptionDaysEdit, 1, 10);

            // Device fingerprint (read-only) + copy button
            mainLayout.Controls.Add(CreateLabel("Device Fingerprint:"), 0, 11);
            var fpPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            _fingerprintEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BackColor = Color.WhiteSmoke,
                Font = new Font("Consolas", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            _fingerprintEdit.Text = _fingerprint.Hash;
            _copyFingerprintButton = new NativeButton
            {
                Text = "Copy",
                Width = 70,
                Height = 28
            };
            _copyFingerprintButton.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(_fingerprint.Hash);
                    ShowStatus("Fingerprint copied to clipboard.", isError: false);
                }
                catch (Exception ex)
                {
                    ShowStatus("Could not copy to clipboard: " + ex.Message, isError: true);
                }
            };
            fpPanel.Controls.Add(_fingerprintEdit);
            fpPanel.Controls.Add(_copyFingerprintButton);
            fpPanel.Layout += (s, e) =>
            {
                _fingerprintEdit.Location = new Point(0, 6);
                _fingerprintEdit.Width = fpPanel.Width - _copyFingerprintButton.Width - 8;
                _copyFingerprintButton.Location = new Point(_fingerprintEdit.Width + 8, 6);
            };
            mainLayout.Controls.Add(fpPanel, 1, 11);

            // Status label
            _statusLabel = new NativeLabel
            {
                Text = string.Empty,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { ForeColor = Color.Red },
                Font = new Font("Segoe UI", 9F, FontStyle.Regular, GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_statusLabel, 0, 12);
            mainLayout.SetColumnSpan(_statusLabel, 2);

            // Buttons (custom — we want to drive OK ourselves once activation
            // succeeds, so we don't inherit EditFormBase).
            _activateButton = new NativeButton
            {
                Text = "Activate",
                Width = 130,
                Height = 36,
                Font = new Font("Segoe UI", 10F, FontStyle.Bold, GraphicsUnit.Point),
                Appearance = { BackColor = Color.FromArgb(0, 122, 204), ForeColor = Color.White }
            };
            _activateButton.Click += OnActivateClick;

            _cancelButton = new NativeButton
            {
                Text = "Exit",
                DialogResult = DialogResult.Cancel,
                Width = 100,
                Height = 36
            };

            var buttonPanel = new NativePanel
            {
                Dock = DockStyle.Bottom,
                Height = 56,
                BorderStyle = BorderStyle.None
            };
            buttonPanel.Controls.Add(_activateButton);
            buttonPanel.Controls.Add(_cancelButton);
            this.Controls.Add(buttonPanel);
            this.Layout += (s, e) =>
            {
                _activateButton.Location = new Point(ClientSize.Width - 240, 10);
                _cancelButton.Location = new Point(ClientSize.Width - 100, 10);
            };

            this.CancelButton = _cancelButton;
            this.AcceptButton = _activateButton;

            ValidateForm();
        }

        private NativeLabel CreateLabel(string text) =>
            new()
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };

        protected override bool ValidateForm()
        {
            var keyOk = !string.IsNullOrWhiteSpace(_licenseKeyEdit.Text) && _licenseKeyEdit.Text.Trim().Length >= 8;
            var companyOk = !string.IsNullOrWhiteSpace(_companyEdit.Text);
            _activateButton.Enabled = keyOk && companyOk;
            return _activateButton.Enabled;
        }

        private void ShowStatus(string message, bool isError)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string, bool>(ShowStatus), message, isError);
                return;
            }
            _statusLabel.Text = message ?? string.Empty;
            _statusLabel.Appearance.ForeColor = isError ? Color.Red : Color.SeaGreen;
        }

        private async void OnActivateClick(object? sender, EventArgs e)
        {
            if (!ValidateForm())
            {
                ShowStatus("Please enter a valid license key (8+ chars) and company name.", isError: true);
                return;
            }

            _activateButton.Enabled = false;
            _cancelButton.Enabled = false;
            ShowStatus("Activating license…", isError: false);
            SetWaitCursor(true);

            try
            {
                var request = new LicenseActivationRequest(
                    LicenseKey: _licenseKeyEdit.Text.Trim(),
                    CompanyName: _companyEdit.Text.Trim(),
                    ContactPerson: _contactEdit.Text?.Trim(),
                    Email: _emailEdit.Text?.Trim(),
                    Phone: _phoneEdit.Text?.Trim(),
                    Address: _addressEdit.Text?.Trim(),
                    MaxUsers: (int)_maxUsersEdit.Value,
                    MaxDevices: (int)_maxDevicesEdit.Value,
                    SubscriptionDays: (int)_subscriptionDaysEdit.Value);

                var license = await _licenseService.ActivateAsync(request, CancellationToken).ConfigureAwait(true);
                ShowStatus(
                    $"License activated. Expires {license.ExpiryDate:yyyy-MM-dd}.",
                    isError: false);
                this.DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                ShowStatus("Activation cancelled.", isError: true);
            }
            catch (Exception ex)
            {
                ShowStatus("Activation failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetWaitCursor(false);
                _cancelButton.Enabled = true;
                ValidateForm();
            }
        }
    }
}
