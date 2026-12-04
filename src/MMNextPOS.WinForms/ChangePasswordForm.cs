using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using DevExpress.Utils;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms;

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
        private PanelControl _mainPanel = null!;
        private LabelControl _titleLabel = null!;
        private LabelControl _subtitleLabel = null!;
        private TextEdit _currentPasswordEdit = null!;
        private TextEdit _newPasswordEdit = null!;
        private TextEdit _confirmPasswordEdit = null!;
        private SimpleButton _changeButton = null!;
        private SimpleButton _cancelButton = null!;
        private LabelControl _statusLabel = null!;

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
            this.MaximumSize = new System.Drawing.Size(460, 560);
            this.StartPosition = FormStartPosition.CenterParent;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowIcon = false;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;

            // Main panel with padding
            _mainPanel = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder,
                Padding = new Padding(40, 30, 40, 30)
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
            _titleLabel = new LabelControl
            {
                Text = "Change Password",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = HorzAlignment.Center } },
                Font = new System.Drawing.Font("Segoe UI", 20F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_titleLabel, 0, 0);

            // Subtitle
            _subtitleLabel = new LabelControl
            {
                Text = "Enter your current and new password",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = HorzAlignment.Center }, ForeColor = System.Drawing.Color.Gray },
                Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_subtitleLabel, 0, 1);

            // Spacer
            var spacer1 = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            layout.Controls.Add(spacer1, 0, 2);

            // Current password label
            var currentPasswordLabel = new LabelControl
            {
                Text = "Current Password",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(currentPasswordLabel, 0, 3);

            // Current password edit
            _currentPasswordEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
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
            var spacer2 = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            layout.Controls.Add(spacer2, 0, 5);

            // New password label
            var newPasswordLabel = new LabelControl
            {
                Text = "New Password",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(newPasswordLabel, 0, 6);

            // New password edit
            _newPasswordEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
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
            var spacer3 = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            layout.Controls.Add(spacer3, 0, 8);

            // Confirm password label
            var confirmPasswordLabel = new LabelControl
            {
                Text = "Confirm New Password",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(confirmPasswordLabel, 0, 9);

            // Confirm password edit
            _confirmPasswordEdit = new TextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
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
            var spacer4 = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            layout.Controls.Add(spacer4, 0, 11);

            // Change button
            _changeButton = new SimpleButton
            {
                Text = "Change Password",
                Dock = DockStyle.Fill,
                Height = 44,
                Font = new System.Drawing.Font("Segoe UI", 11F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point),
                Appearance =
                {
                    BackColor = System.Drawing.Color.FromArgb(0, 122, 204),
                    ForeColor = System.Drawing.Color.White
                }
            };
            _changeButton.Click += OnChangeClick;
            layout.Controls.Add(_changeButton, 0, 12);

            // Cancel button
            _cancelButton = new SimpleButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Height = 40,
                Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Appearance =
                {
                    BackColor = System.Drawing.Color.Transparent,
                    ForeColor = System.Drawing.Color.FromArgb(100, 100, 100)
                },
                ButtonStyle = DevExpress.XtraEditors.Controls.BorderStyles.Simple
            };
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;
            layout.Controls.Add(_cancelButton, 0, 13);

            // Spacer
            var spacer5 = new PanelControl
            {
                Dock = DockStyle.Fill,
                BorderStyle = DevExpress.XtraEditors.Controls.BorderStyles.NoBorder
            };
            layout.Controls.Add(spacer5, 0, 14);

            // Status label
            _statusLabel = new LabelControl
            {
                Text = "",
                AutoSizeMode = LabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = HorzAlignment.Center }, ForeColor = System.Drawing.Color.Red },
                Font = new System.Drawing.Font("Segoe UI", 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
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

            _statusLabel.Text = message;
            _statusLabel.Appearance.ForeColor = isError ? System.Drawing.Color.Red : System.Drawing.Color.Green;
        }
    }
}
