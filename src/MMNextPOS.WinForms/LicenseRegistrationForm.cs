using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// First-run business registration. The owner only enters their
    /// business name, their name, phone, email and address — no license
    /// key. On Register the service generates the internal license,
    /// applies standard-plan defaults and binds this device automatically
    /// (motherboard/disk serial hashes are captured in the background).
    /// Returns <see cref="DialogResult.OK"/> only when registration
    /// succeeds; <see cref="DialogResult.Cancel"/> otherwise.
    /// </summary>
    public partial class LicenseRegistrationForm : AsyncFormBase
    {
        private readonly ILicenseInfoService _licenseService;

        private NativeTextEdit _businessEdit = null!;
        private NativeTextEdit _ownerEdit = null!;
        private NativeTextEdit _phoneEdit = null!;
        private NativeTextEdit _emailEdit = null!;
        private NativeMemoEdit _addressEdit = null!;
        private NativeLabel _statusLabel = null!;
        private NativeButton _registerButton = null!;
        private NativeButton _exitButton = null!;

        public LicenseRegistrationForm(
            ILicenseInfoService licenseService,
            IDeviceFingerprintService fingerprintService)
        {
            _licenseService = licenseService ?? throw new ArgumentNullException(nameof(licenseService));
            // Fingerprint/serial capture happens inside the service at
            // registration time; the parameter stays for DI compatibility.
            _ = fingerprintService ?? throw new ArgumentNullException(nameof(fingerprintService));

            InitializeComponent();
        }

        /// <summary>
        /// Optional pre-population from a prior <see cref="LicenseStatus"/>
        /// (re-registration after expiry / device change).
        /// </summary>
        public void Prepopulate(LicenseStatus status)
        {
            if (status == null) return;

            if (!status.IsValid && status.License == null)
            {
                ShowStatus("Welcome! Tell us about your business to get started.", isError: false);
            }
            else if (!status.IsValid)
            {
                ShowStatus(status.Message, isError: true);
            }

            if (status.License != null)
            {
                _businessEdit.Text = status.License.CompanyName;
                _ownerEdit.Text = status.License.ContactPerson;
                _phoneEdit.Text = status.License.Phone;
                _emailEdit.Text = status.License.Email;
                _addressEdit.Text = status.License.Address;
            }

            ValidateForm();
        }

        private void InitializeComponent()
        {
            Text = "MMNext POS — Register Your Business";
            Size = new Size(560, 760);
            MinimumSize = new Size(520, 720);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            MinimizeBox = true;
            KeyPreview = true;
            BackColor = BrandTheme.Cream;
            ForeColor = BrandTheme.Text;

            Controls.Add(BuildCard());
            Controls.Add(BuildHeader());

            ValidateForm();
            Load += (s, e) => _businessEdit.Focus();
        }

        private Panel BuildHeader()
        {
            var header = new GradientHeaderPanel
            {
                Dock = DockStyle.Top,
                Height = 118,
                Padding = new Padding(28, 22, 28, 18)
            };

            var badge = BrandAssets.CreateLogoBox(72);
            badge.Dock = DockStyle.Left;
            badge.Width = 72;

            var titlePanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.Transparent,
                Padding = new Padding(18, 4, 0, 0)
            };
            var title = new Label
            {
                Text = "MMNext POS",
                Dock = DockStyle.Top,
                Height = 40,
                Font = new Font(BrandTheme.FontFamily, 22F, FontStyle.Bold),
                BackColor = Color.Transparent,
                ForeColor = Color.White
            };
            var subtitle = new Label
            {
                Text = "Register your business to get started",
                Dock = DockStyle.Top,
                Height = 26,
                Font = new Font(BrandTheme.FontFamily, 11F),
                BackColor = Color.Transparent,
                ForeColor = BrandTheme.Accent
            };
            titlePanel.Controls.Add(subtitle);
            titlePanel.Controls.Add(title);

            header.Controls.Add(titlePanel);
            header.Controls.Add(badge);
            return header;
        }

        private Panel BuildCard()
        {
            var outer = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(28, 24, 28, 20)
            };

            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(28, 22, 28, 18)
            };
            outer.Controls.Add(card);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 0
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            card.Controls.Add(layout);

            _businessEdit = AddField(layout, "Business Name *", "e.g. Shwe Myanmar Store", maxLength: 200);
            _ownerEdit = AddField(layout, "Your Name *", "e.g. Aung Aung", maxLength: 100);
            _phoneEdit = AddField(layout, "Phone *", "e.g. 09 123 456 789", maxLength: 20);
            _emailEdit = AddField(layout, "Email *", "e.g. shop@example.com", maxLength: 100);

            AddLabel(layout, "Address");
            _addressEdit = new NativeMemoEdit
            {
                Dock = DockStyle.Fill,
                Font = BrandTheme.BodyFont,
                Properties = { MaxLength = 300, NullValuePrompt = "Shop address (optional)" }
            };
            BrandTheme.StyleInput(_addressEdit);
            AddRow(layout, _addressEdit, 58);

            var note = new Label
            {
                Text = "No license key needed. This device will be registered automatically.",
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                TextAlign = ContentAlignment.MiddleLeft
            };
            AddRow(layout, note, 24);

            _statusLabel = new NativeLabel
            {
                Text = string.Empty,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                Appearance = { ForeColor = BrandTheme.Danger }
            };
            AddRow(layout, _statusLabel, 36);

            _registerButton = new NativeButton
            {
                Text = "Register",
                Dock = DockStyle.Fill,
                Height = 50,
                Font = new Font(BrandTheme.FontFamily, 13F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                BackColor = BrandTheme.Primary,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            BrandTheme.StylePrimaryButton(_registerButton);
            _registerButton.Click += OnRegisterClick;
            AddRow(layout, _registerButton, 56);

            _exitButton = new NativeButton
            {
                Text = "Exit",
                DialogResult = DialogResult.Cancel,
                Dock = DockStyle.Fill,
                Font = BrandTheme.BodyFont,
                FlatStyle = FlatStyle.Flat,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.MutedText,
                Cursor = Cursors.Hand
            };
            BrandTheme.StyleGhostButton(_exitButton);
            AddRow(layout, _exitButton, 34);

            AcceptButton = _registerButton;
            CancelButton = _exitButton;
            return outer;
        }

        private NativeTextEdit AddField(TableLayoutPanel layout, string label, string placeholder, int maxLength)
        {
            AddLabel(layout, label);
            var edit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties = { MaxLength = maxLength, NullValuePrompt = placeholder }
            };
            BrandTheme.StyleInput(edit);
            edit.EditValueChanged += (s, e) => ValidateForm();
            AddRow(layout, edit, 40);
            return edit;
        }

        private static void AddLabel(TableLayoutPanel layout, string text)
        {
            var label = new Label
            {
                Text = text,
                Dock = DockStyle.Fill
            };
            BrandTheme.StyleFieldLabel(label);
            AddRow(layout, label, 26);
        }

        private static void AddRow(TableLayoutPanel layout, Control control, int height)
        {
            layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(control, 0, layout.RowCount - 1);
        }

        protected override bool ValidateForm()
        {
            var ok = IsValid(out _);
            _registerButton.Enabled = ok;
            _registerButton.BackColor = ok ? BrandTheme.Primary : BrandTheme.Border;
            _registerButton.ForeColor = ok ? BrandTheme.OnPrimary : BrandTheme.MutedText;
            return ok;
        }

        private bool IsValid(out string message)
        {
            if (string.IsNullOrWhiteSpace(_businessEdit.Text))
            {
                message = "Please enter your business name.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(_ownerEdit.Text))
            {
                message = "Please enter your name.";
                return false;
            }

            if ((_phoneEdit.Text ?? string.Empty).Count(char.IsDigit) < 7)
            {
                message = "Please enter a valid phone number.";
                return false;
            }

            var email = (_emailEdit.Text ?? string.Empty).Trim();
            var at = email.IndexOf('@');
            if (at <= 0 || email.IndexOf('.', at) <= at + 1 || email.Contains(' '))
            {
                message = "Please enter a valid email address.";
                return false;
            }

            message = string.Empty;
            return true;
        }

        private void ShowStatus(string message, bool isError)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string, bool>(ShowStatus), message, isError);
                return;
            }

            _statusLabel.Text = message ?? string.Empty;
            _statusLabel.Appearance.ForeColor = isError ? BrandTheme.Danger : BrandTheme.Primary;
        }

        private async void OnRegisterClick(object? sender, EventArgs e)
        {
            if (!IsValid(out var message))
            {
                ShowStatus(message, isError: true);
                return;
            }

            _registerButton.Text = "Registering…";
            _registerButton.Enabled = false;
            _exitButton.Enabled = false;
            ShowStatus("Registering your business…", isError: false);
            SetWaitCursor(true);

            try
            {
                var request = new BusinessRegistrationRequest(
                    BusinessName: _businessEdit.Text.Trim(),
                    OwnerName: _ownerEdit.Text.Trim(),
                    Phone: _phoneEdit.Text.Trim(),
                    Email: _emailEdit.Text.Trim(),
                    Address: string.IsNullOrWhiteSpace(_addressEdit.Text) ? null : _addressEdit.Text.Trim());

                var license = await _licenseService.RegisterAsync(request, CancellationToken).ConfigureAwait(true);
                ShowStatus(
                    $"Welcome, {license.CompanyName}! Registration complete.",
                    isError: false);
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                ShowStatus("Registration cancelled.", isError: true);
            }
            catch (Exception ex)
            {
                ShowStatus("Registration failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetWaitCursor(false);
                _registerButton.Text = "Register";
                _exitButton.Enabled = true;
                ValidateForm();
            }
        }
    }
}
