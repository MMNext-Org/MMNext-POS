using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Manager-approval prompt (POS standard): void/refund, discount over
    /// 10%, price override, no-sale drawer and large stock adjustments need
    /// a manager to prove identity with password or PIN at the till. The
    /// approver must actually hold the permission — verified server-side in
    /// PosAuthService, never by hiding the button alone.
    /// </summary>
    public sealed class ManagerApprovalDialog : AsyncFormBase
    {
        private readonly IPosAuthService _authService;
        private readonly string _permission;
        private readonly NativeTextEdit _usernameEdit;
        private readonly NativeTextEdit _passwordEdit;
        private readonly NativeCheckEdit _usePinCheck;
        private readonly PinPadControl _pinPad;
        private readonly NativeLabel _errorLabel;
        private readonly NativeButton _approveButton;

        /// <summary>The verified manager, set when DialogResult is OK.</summary>
        public User? Approver { get; private set; }

        public ManagerApprovalDialog(IPosAuthService authService, string permission, string actionLabel)
        {
            _authService = authService ?? throw new ArgumentNullException(nameof(authService));
            _permission = permission;

            Text = "Manager Approval";
            Size = new Size(380, 640);
            MinimumSize = new Size(350, 560);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = BrandTheme.Cream;

            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(14), Padding = new Padding(18) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 9 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));  // title
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));   // accent
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));  // action
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // username label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // username
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));  // use-pin toggle
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // password / pin pad
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));  // error
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));  // buttons

            layout.Controls.Add(new NativeLabel
            {
                Text = "Manager Approval လိုအပ်သည်",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = BrandTheme.HeadingFont
            }, 0, 0);
            layout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            layout.Controls.Add(new NativeLabel
            {
                Text = actionLabel,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.MutedText },
                Font = BrandTheme.BodyFont
            }, 0, 2);
            layout.Controls.Add(FieldLabel("Manager username"), 0, 3);

            _usernameEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties = { NullValuePrompt = "Manager username", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_usernameEdit);
            layout.Controls.Add(_usernameEdit, 0, 4);

            _usePinCheck = new NativeCheckEdit
            {
                Text = "Use PIN instead of password",
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.Text,
                Font = BrandTheme.BodyFont
            };
            _usePinCheck.CheckedChanged += (s, e) => RefreshSecretMode();
            layout.Controls.Add(_usePinCheck, 0, 5);

            var secretPanel = new Panel { Dock = DockStyle.Fill, BackColor = BrandTheme.Surface };
            _passwordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Top,
                Height = 40,
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties =
                {
                    PasswordChar = '●',
                    UseSystemPasswordChar = true,
                    NullValuePrompt = "Manager password",
                    NullValuePromptShowForEmptyValue = true
                }
            };
            BrandTheme.StyleInput(_passwordEdit);
            _pinPad = new PinPadControl { Dock = DockStyle.Fill, Visible = false };
            secretPanel.Controls.Add(_pinPad);
            secretPanel.Controls.Add(_passwordEdit);
            layout.Controls.Add(secretPanel, 0, 6);

            _errorLabel = new NativeLabel
            {
                Text = string.Empty,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.DangerText },
                Font = BrandTheme.SmallFont
            };
            layout.Controls.Add(_errorLabel, 0, 7);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            _approveButton = new NativeButton
            {
                Text = "Approve",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 6, 0),
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_approveButton);
            _approveButton.Click += async (s, e) => await VerifyAsync();
            var cancel = new NativeButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 6, 0, 0)
            };
            BrandTheme.StyleGhostButton(cancel);
            cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(_approveButton, 0, 0);
            buttons.Controls.Add(cancel, 1, 0);
            layout.Controls.Add(buttons, 0, 8);

            card.Controls.Add(layout);
            Controls.Add(card);
            Load += (s, e) => _usernameEdit.Focus();
        }

        private static NativeLabel FieldLabel(string text) => new()
        {
            Text = text,
            Dock = DockStyle.Fill,
            AutoSizeMode = NativeLabelAutoSizeMode.None,
            BackColor = BrandTheme.Surface,
            Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
        };

        private void RefreshSecretMode()
        {
            var usePin = _usePinCheck.Checked;
            _pinPad.Visible = usePin;
            _passwordEdit.Visible = !usePin;
            if (usePin) _pinPad.ClearPin();
            else _passwordEdit.Focus();
        }

        private async Task VerifyAsync()
        {
            var username = _usernameEdit.Text?.Trim() ?? string.Empty;
            var usePin = _usePinCheck.Checked;
            var secret = usePin ? _pinPad.Pin : _passwordEdit.Text ?? string.Empty;
            if (username.Length == 0 || secret.Length == 0)
            {
                _errorLabel.Text = "Manager username နဲ့ password/PIN ထည့်ပါ။";
                return;
            }

            _approveButton.Enabled = false;
            _errorLabel.Text = string.Empty;
            try
            {
                var result = await _authService.VerifyManagerApprovalAsync(
                    username, secret, usePin, _permission, CancellationToken);
                if (result.Approved && result.Approver != null)
                {
                    Approver = result.Approver;
                    DialogResult = DialogResult.OK;
                    return;
                }
                _errorLabel.Text = result.Error ?? "Approval denied.";
                if (usePin) _pinPad.ClearPin();
                else _passwordEdit.Text = string.Empty;
            }
            catch (Exception ex)
            {
                _errorLabel.Text = FormLocalizer.TranslateMessage($"Approval failed: {ex.Message}");
            }
            finally
            {
                _approveButton.Enabled = true;
            }
        }
    }
}
