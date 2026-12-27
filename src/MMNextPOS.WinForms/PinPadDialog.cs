using System;
using System.Drawing;
using System.Windows.Forms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Touch-friendly numeric PIN pad (4-6 digits) shared by cashier PIN
    /// login and the manager-approval prompt. Brand themed: cream card,
    /// deep-green primary keys, light-green accent.
    /// </summary>
    public sealed class PinPadControl : UserControl
    {
        private string _pin = string.Empty;
        private readonly NativeLabel _dotsLabel;

        public event EventHandler? PinChanged;

        public string Pin => _pin;

        public PinPadControl()
        {
            BackColor = BrandTheme.Surface;
            Size = new Size(240, 300);

            _dotsLabel = new NativeLabel
            {
                Text = "○ ○ ○ ○",
                Dock = DockStyle.Top,
                Height = 40,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = new Font(BrandTheme.FontFamily, 18F, FontStyle.Bold)
            };
            Controls.Add(_dotsLabel);

            var keys = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 4,
                Padding = new Padding(6)
            };
            for (var i = 0; i < 3; i++)
                keys.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
            for (var i = 0; i < 4; i++)
                keys.RowStyles.Add(new RowStyle(SizeType.Percent, 25F));

            var labels = new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Clear", "0", "⌫" };
            for (var i = 0; i < labels.Length; i++)
            {
                var label = labels[i];
                var key = new NativeButton
                {
                    Text = label,
                    Dock = DockStyle.Fill,
                    Margin = new Padding(4),
                    Font = new Font(BrandTheme.FontFamily, label.Length == 1 ? 16F : 10F, FontStyle.Bold)
                };
                if (label is "Clear" or "⌫")
                    BrandTheme.StyleGhostButton(key);
                else
                    BrandTheme.StyleSecondaryButton(key);
                key.Click += (s, e) => Press(label);
                keys.Controls.Add(key, i % 3, i / 3);
            }
            Controls.Add(keys);
            keys.BringToFront();
        }

        public void ClearPin()
        {
            _pin = string.Empty;
            RefreshDots();
            PinChanged?.Invoke(this, EventArgs.Empty);
        }

        private void Press(string label)
        {
            switch (label)
            {
                case "Clear":
                    _pin = string.Empty;
                    break;
                case "⌫":
                    if (_pin.Length > 0) _pin = _pin.Substring(0, _pin.Length - 1);
                    break;
                default:
                    if (_pin.Length < 6) _pin += label;
                    break;
            }
            RefreshDots();
            PinChanged?.Invoke(this, EventArgs.Empty);
        }

        private void RefreshDots()
        {
            var filled = new string('●', _pin.Length);
            var empty = new string('○', Math.Max(0, 4 - _pin.Length));
            _dotsLabel.Text = string.Join(" ", (filled + empty).ToCharArray());
        }
    }

    /// <summary>
    /// Cashier PIN login dialog: username + PIN pad. Verification itself is
    /// done by the caller (LoginForm via IPosAuthService) so lockout and
    /// tenant handling stay in one place.
    /// </summary>
    public sealed class PinPadDialog : AsyncFormBase
    {
        private readonly NativeTextEdit _usernameEdit;
        private readonly PinPadControl _pinPad;
        private readonly NativeButton _okButton;

        public string Username => _usernameEdit.Text?.Trim() ?? string.Empty;
        public string Pin => _pinPad.Pin;

        public PinPadDialog(string? prefillUsername = null)
        {
            Text = "Cashier PIN Login";
            Size = new Size(340, 560);
            MinimumSize = new Size(320, 520);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            BackColor = BrandTheme.Cream;

            var card = new CardPanel { Dock = DockStyle.Fill, Margin = new Padding(14), Padding = new Padding(18) };
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));  // title
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 8));   // accent
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));  // username label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));  // username
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));  // pin pad
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));  // buttons

            var title = new NativeLabel
            {
                Text = "PIN ဖြင့် ဝင်ရန်",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                TextAlign = ContentAlignment.MiddleCenter,
                BackColor = BrandTheme.Surface,
                Appearance = { ForeColor = BrandTheme.PrimaryText },
                Font = BrandTheme.HeadingFont
            };
            layout.Controls.Add(title, 0, 0);
            layout.Controls.Add(BrandTheme.CreateAccentBar(), 0, 1);
            layout.Controls.Add(new NativeLabel
            {
                Text = "Username",
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                BackColor = BrandTheme.Surface,
                Font = new Font(BrandTheme.FontFamily, 10F, FontStyle.Bold)
            }, 0, 2);

            _usernameEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Text = prefillUsername ?? string.Empty,
                Font = new Font(BrandTheme.FontFamily, 12F),
                Properties = { NullValuePrompt = "Cashier username", NullValuePromptShowForEmptyValue = true }
            };
            BrandTheme.StyleInput(_usernameEdit);
            _usernameEdit.TextChanged += (s, e) => RefreshOk();
            layout.Controls.Add(_usernameEdit, 0, 3);

            _pinPad = new PinPadControl { Dock = DockStyle.Fill };
            _pinPad.PinChanged += (s, e) => RefreshOk();
            layout.Controls.Add(_pinPad, 0, 4);

            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            _okButton = new NativeButton
            {
                Text = "Sign In",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 6, 6, 0),
                Enabled = false,
                Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold)
            };
            BrandTheme.StylePrimaryButton(_okButton);
            _okButton.Click += (s, e) => DialogResult = DialogResult.OK;
            var cancel = new NativeButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Margin = new Padding(6, 6, 0, 0)
            };
            BrandTheme.StyleGhostButton(cancel);
            cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            buttons.Controls.Add(_okButton, 0, 0);
            buttons.Controls.Add(cancel, 1, 0);
            layout.Controls.Add(buttons, 0, 5);

            card.Controls.Add(layout);
            Controls.Add(card);
            AcceptButton = _okButton;
            Load += (s, e) => _usernameEdit.Focus();
        }

        private void RefreshOk()
            => _okButton.Enabled = Username.Length > 0 && Pin.Length >= 4 && Pin.Length <= 6;
    }
}
