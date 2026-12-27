using System;
using System.Drawing;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// First-run create-admin dialog, shown once after business
    /// registration when the database has no users yet. The owner picks
    /// the admin username/password they will log in with; defaults
    /// (company, roles, location, category, units, tax) are seeded by
    /// <see cref="IFirstRunSetupService"/>. Never shown on installs that
    /// already have users. Returns <see cref="DialogResult.OK"/> only
    /// when the admin account was created.
    /// </summary>
    public partial class FirstRunAdminForm : AsyncFormBase
    {
        private readonly IFirstRunSetupService _setupService;
        private readonly ILicenseInfoService _licenseService;

        private NativeTextEdit _usernameEdit = null!;
        private NativeTextEdit _passwordEdit = null!;
        private NativeTextEdit _confirmEdit = null!;
        private NativeLabel _statusLabel = null!;
        private NativeButton _createButton = null!;
        private NativeButton _exitButton = null!;

        public FirstRunAdminForm(
            IFirstRunSetupService setupService,
            ILicenseInfoService licenseService)
        {
            _setupService = setupService ?? throw new ArgumentNullException(nameof(setupService));
            _licenseService = licenseService ?? throw new ArgumentNullException(nameof(licenseService));

            InitializeComponent();
        }

        private void InitializeComponent()
        {
            Text = "MMNext POS — Create Admin Account";
            Size = new Size(520, 640);
            MinimumSize = new Size(480, 600);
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
            Load += (s, e) => _usernameEdit.Focus();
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
                Text = "Create your admin account to finish setup",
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

            _usernameEdit = AddField(layout, "Admin Username *", "e.g. admin", maxLength: 50, isPassword: false);
            _passwordEdit = AddField(layout, "Password *", "At least 8 characters", maxLength: 100, isPassword: true);
            _confirmEdit = AddField(layout, "Confirm Password *", "Type the password again", maxLength: 100, isPassword: true);

            var note = new Label
            {
                Text = "This account has full access. Keep the password safe — you will use it to log in.",
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                ForeColor = BrandTheme.MutedText,
                TextAlign = ContentAlignment.MiddleLeft
            };
            AddRow(layout, note, 36);

            _statusLabel = new NativeLabel
            {
                Text = string.Empty,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = BrandTheme.SmallFont,
                Appearance = { ForeColor = BrandTheme.DangerText }
            };
            AddRow(layout, _statusLabel, 36);

            _createButton = new NativeButton
            {
                Text = "Create Admin Account",
                Dock = DockStyle.Fill,
                Height = 50,
                Font = new Font(BrandTheme.FontFamily, 13F, FontStyle.Bold),
                FlatStyle = FlatStyle.Flat,
                BackColor = BrandTheme.Primary,
                ForeColor = Color.White,
                Cursor = Cursors.Hand
            };
            BrandTheme.StylePrimaryButton(_createButton);
            _createButton.Click += OnCreateClick;
            AddRow(layout, _createButton, 56);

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

            AcceptButton = _createButton;
            CancelButton = _exitButton;
            return outer;
        }

        private NativeTextEdit AddField(
            TableLayoutPanel layout, string label, string placeholder, int maxLength, bool isPassword)
        {
            AddLabel(layout, label);
            var edit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Font = new Font(BrandTheme.FontFamily, 11F),
                Properties =
                {
                    MaxLength = maxLength,
                    NullValuePrompt = placeholder,
                    PasswordChar = isPassword ? '●' : '\0',
                    UseSystemPasswordChar = isPassword
                }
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
            _createButton.Enabled = ok;
            _createButton.BackColor = ok ? BrandTheme.Primary : BrandTheme.Border;
            _createButton.ForeColor = ok ? BrandTheme.OnPrimary : BrandTheme.MutedText;
            return ok;
        }

        private bool IsValid(out string message)
        {
            if ((_usernameEdit.Text ?? string.Empty).Trim().Length < 3)
            {
                message = "Username must be at least 3 characters.";
                return false;
            }

            if ((_passwordEdit.Text ?? string.Empty).Length < 8)
            {
                message = "Password must be at least 8 characters.";
                return false;
            }

            if (!string.Equals(_passwordEdit.Text, _confirmEdit.Text, StringComparison.Ordinal))
            {
                message = "Passwords do not match.";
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

            _statusLabel.Text = FormLocalizer.TranslateMessage(message ?? string.Empty);
            _statusLabel.Appearance.ForeColor = isError ? BrandTheme.DangerText : BrandTheme.PrimaryText;
        }

        private async void OnCreateClick(object? sender, EventArgs e)
        {
            if (!IsValid(out var message))
            {
                ShowStatus(message, isError: true);
                return;
            }

            _createButton.Text = "Creating…";
            _createButton.Enabled = false;
            _exitButton.Enabled = false;
            ShowStatus("Creating your admin account…", isError: false);
            SetWaitCursor(true);

            try
            {
                // Name the seeded company after the registered business.
                string? businessName = null;
                try
                {
                    var license = await _licenseService.GetCurrentAsync(CancellationToken)
                        .ConfigureAwait(true);
                    businessName = license?.CompanyName;
                }
                catch
                {
                    // Non-critical: setup falls back to a default name.
                }

                await _setupService.CreateAdminAsync(
                    _usernameEdit.Text.Trim(),
                    _passwordEdit.Text,
                    businessName,
                    CancellationToken).ConfigureAwait(true);

                ShowStatus("Admin account created. You can now log in.", isError: false);
                DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                ShowStatus("Setup cancelled.", isError: true);
            }
            catch (Exception ex)
            {
                ShowStatus("Setup failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetWaitCursor(false);
                _createButton.Text = "Create Admin Account";
                _exitButton.Enabled = true;
                ValidateForm();
            }
        }
    }
}
