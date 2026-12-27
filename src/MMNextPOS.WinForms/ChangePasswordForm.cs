using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Form for changing the current user's password.
    /// Requires the current password to be entered.
    /// </summary>
    public partial class ChangePasswordForm : AsyncFormBase
    {
        private readonly IUserService _userService;
        private readonly IUserSession _userSession;

        // UI Controls
        private NativePanel _mainPanel = null!;
        private NativeLabel _titleLabel = null!;
        private NativeLabel _subtitleLabel = null!;
        private NativeTextEdit _currentPasswordEdit = null!;
        private NativeTextEdit _newPasswordEdit = null!;
        private NativeTextEdit _confirmPasswordEdit = null!;
        private NativeButton _changeButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeLabel _statusLabel = null!;

        public ChangePasswordForm(
            IUserService userService,
            IUserSession userSession)
        {
            _userService = userService ?? throw new ArgumentNullException(nameof(userService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));

            InitializeComponent();
        }

        private void InitializeComponent()
        {
            // Form setup
            this.Text = "Change Password";
            this.Size = new System.Drawing.Size(460, 560);
            this.MinimumSize = new System.Drawing.Size(460, 560);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = true;
            this.MinimizeBox = true;
            this.ShowIcon = false;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;

            // Main panel with padding
            _mainPanel = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(36, 28, 36, 24)
            };
            this.Controls.Add(_mainPanel);

            // Table layout: controls stack top-to-bottom in intended order (no inverted Dock.Top stacking)
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 16,
                AutoSize = false
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));   // 0 title
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // 1 subtitle
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // 2 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 3 current password label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 4 current password edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 5 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 6 new password label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 7 new password edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 8 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 9 confirm password label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 10 confirm password edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // 11 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));   // 12 change button
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));   // 13 cancel button
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 14 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));  // 15 status label (fills remainder)

            // Title
            _titleLabel = new NativeLabel
            {
                Text = "Change Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center } },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 20F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_titleLabel, 0, 0);

            // Subtitle
            _subtitleLabel = new NativeLabel
            {
                Text = "Enter your current and new password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.MutedText },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_subtitleLabel, 0, 1);

            // Spacer
            var spacer1 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer1, 0, 2);

            // Current password label
            var currentPasswordLabel = new NativeLabel
            {
                Text = "Current Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(currentPasswordLabel, 0, 3);

            // Current password edit
            _currentPasswordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    PasswordChar = '●',
                    Padding = new Padding(10, 0, 10, 0),
                    NullValuePrompt = "Enter current password",
                    NullValuePromptShowForEmptyValue = true,
                    UseSystemPasswordChar = true
                }
            };
            _currentPasswordEdit.KeyDown += OnKeyDown;
            layout.Controls.Add(_currentPasswordEdit, 0, 4);

            // Spacer
            var spacer2 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer2, 0, 5);

            // New password label
            var newPasswordLabel = new NativeLabel
            {
                Text = "New Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(newPasswordLabel, 0, 6);

            // New password edit
            _newPasswordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    PasswordChar = '●',
                    Padding = new Padding(10, 0, 10, 0),
                    NullValuePrompt = "Enter new password (min 6 characters)",
                    NullValuePromptShowForEmptyValue = true,
                    UseSystemPasswordChar = true
                }
            };
            _newPasswordEdit.KeyDown += OnKeyDown;
            layout.Controls.Add(_newPasswordEdit, 0, 7);

            // Spacer
            var spacer3 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer3, 0, 8);

            // Confirm password label
            var confirmPasswordLabel = new NativeLabel
            {
                Text = "Confirm New Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(confirmPasswordLabel, 0, 9);

            // Confirm password edit
            _confirmPasswordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    PasswordChar = '●',
                    Padding = new Padding(10, 0, 10, 0),
                    NullValuePrompt = "Confirm new password",
                    NullValuePromptShowForEmptyValue = true,
                    UseSystemPasswordChar = true
                }
            };
            _confirmPasswordEdit.KeyDown += OnKeyDown;
            layout.Controls.Add(_confirmPasswordEdit, 0, 10);

            // Spacer
            var spacer4 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer4, 0, 11);

            // Change button
            _changeButton = new NativeButton
            {
                Text = "Change Password",
                Dock = DockStyle.Fill,
                Height = 48,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point),
                Appearance =
                {
                    BackColor = BrandTheme.Primary,
                    ForeColor = System.Drawing.Color.White
                }
            };
            BrandTheme.StylePrimaryButton(_changeButton);
            _changeButton.Click += OnChangeClick;
            layout.Controls.Add(_changeButton, 0, 12);

            // Cancel button
            _cancelButton = new NativeButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Height = 48,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Appearance =
                {
                    BackColor = System.Drawing.Color.Transparent,
                    ForeColor = BrandTheme.MutedText
                },
                ButtonStyle = NativeBorderStyle.Simple
            };
            BrandTheme.StyleGhostButton(_cancelButton);
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;
            layout.Controls.Add(_cancelButton, 0, 13);

            // Spacer
            var spacer5 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer5, 0, 14);

            // Status label
            _statusLabel = new NativeLabel
            {
                Text = "",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.DangerText },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_statusLabel, 0, 15);

            _mainPanel.Controls.Add(layout);

            // Focus current password field on load
            this.Load += (s, e) => _currentPasswordEdit.Focus();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OnChangeClick(_changeButton, EventArgs.Empty);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
            }
        }

        private async void OnChangeClick(object? sender, EventArgs e)
        {
            var currentPassword = _currentPasswordEdit.Text;
            var newPassword = _newPasswordEdit.Text;
            var confirmPassword = _confirmPasswordEdit.Text;

            if (string.IsNullOrWhiteSpace(currentPassword))
            {
                ShowStatus("Please enter your current password", true);
                _currentPasswordEdit.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(newPassword))
            {
                ShowStatus("Please enter a new password", true);
                _newPasswordEdit.Focus();
                return;
            }

            if (newPassword.Length < 6)
            {
                ShowStatus("New password must be at least 6 characters", true);
                _newPasswordEdit.Focus();
                return;
            }

            if (newPassword != confirmPassword)
            {
                ShowStatus("New passwords do not match", true);
                _confirmPasswordEdit.Focus();
                return;
            }

            if (currentPassword == newPassword)
            {
                ShowStatus("New password must be different from current password", true);
                _newPasswordEdit.Focus();
                return;
            }

            _changeButton.Enabled = false;
            _cancelButton.Enabled = false;
            _currentPasswordEdit.Enabled = false;
            _newPasswordEdit.Enabled = false;
            _confirmPasswordEdit.Enabled = false;
            ShowStatus("Changing password...", false);

            try
            {
                await RunAsync(async ct =>
                {
                    if (!_userSession.IsAuthenticated)
                        throw new InvalidOperationException("No authenticated user");

                    var success = await _userService.ChangePasswordAsync(
                        _userSession.CurrentUser!.Id,
                        currentPassword,
                        newPassword,
                        ct);

                    if (!success)
                        throw new UnauthorizedAccessException("Current password is incorrect");
                });

                // Success
                ShowStatus("Password changed successfully!", false);
                await Task.Delay(1000);
                this.DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex)
            {
                ShowStatus(ex.Message, true);
            }
            catch (UnauthorizedAccessException ex)
            {
                ShowStatus(ex.Message, true);
                _currentPasswordEdit.Text = "";
                _currentPasswordEdit.Focus();
            }
            catch (Exception ex)
            {
                ShowStatus($"Failed to change password: {ex.Message}", true);
            }
            finally
            {
                _changeButton.Enabled = true;
                _cancelButton.Enabled = true;
                _currentPasswordEdit.Enabled = true;
                _newPasswordEdit.Enabled = true;
                _confirmPasswordEdit.Enabled = true;
            }
        }

        private void ShowStatus(string message, bool isError)
        {
            if (InvokeRequired)
            {
                Invoke(new Action<string, bool>(ShowStatus), message, isError);
                return;
            }

            _statusLabel.Text = FormLocalizer.TranslateMessage(message);
            _statusLabel.Appearance.ForeColor = isError ? BrandTheme.DangerText : BrandTheme.PrimaryText;
        }
    }
}
