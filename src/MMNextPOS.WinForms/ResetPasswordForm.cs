using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;
using MySqlConnector;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Form for admin to reset another user's password.
    /// Does not require the current password.
    /// </summary>
    public partial class ResetPasswordForm : AsyncFormBase
    {
        private readonly IUserService _userService;
        private readonly IUserSession _userSession;

        // UI Controls
        private NativePanel _mainPanel = null!;
        private NativeLabel _titleLabel = null!;
        private NativeLabel _subtitleLabel = null!;
        private NativeLookUpEdit _userLookup = null!;
        private NativeTextEdit _newPasswordEdit = null!;
        private NativeTextEdit _confirmPasswordEdit = null!;
        private NativeCheckEdit _showPasswordCheck = null!;
        private NativeTextEdit _verificationCodeEdit = null!;
        private NativeButton _resetButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeLabel _statusLabel = null!;
        private List<User> _users = new();

        public ResetPasswordForm(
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
            this.Text = "Reset User Password";
            this.Size = new System.Drawing.Size(480, 640);
            this.MinimumSize = new System.Drawing.Size(480, 640);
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
                RowCount = 22,
                AutoSize = false
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));   // 0 title
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));   // 1 subtitle
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // 2 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 3 user label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 4 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 5 user lookup
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 6 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 7 new password label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 8 new password edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 9 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 10 confirm password label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 11 confirm password edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));   // 12 verification code label
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));   // 13 verification code edit
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));   // 14 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));   // 15 show password check
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));   // 16 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));   // 17 reset button
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));   // 18 cancel button
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));   // 19 spacer
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));  // 20 status label (fills remainder)
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));    // 21 trailing (empty)

            // Title
            _titleLabel = new NativeLabel
            {
                Text = "Reset User Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center } },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 20F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_titleLabel, 0, 0);

            // Subtitle
            _subtitleLabel = new NativeLabel
            {
                Text = "Select a user and set a new password",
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

            // User selection label
            var userLabel = new NativeLabel
            {
                Text = "Select User",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(userLabel, 0, 3);

            // Spacer
            var spacer2 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer2, 0, 4);

            // User lookup
            _userLookup = new NativeLookUpEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    NullText = "Select a user",
                    Padding = new Padding(10, 0, 10, 0)
                }
            };
            layout.Controls.Add(_userLookup, 0, 5);

            // Spacer
            var spacer3 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer3, 0, 6);

            // New password label
            var newPasswordLabel = new NativeLabel
            {
                Text = "New Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(newPasswordLabel, 0, 7);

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
            layout.Controls.Add(_newPasswordEdit, 0, 8);

            // Spacer
            var spacer4 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer4, 0, 9);

            // Confirm password label
            var confirmPasswordLabel = new NativeLabel
            {
                Text = "Confirm New Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(confirmPasswordLabel, 0, 10);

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
            layout.Controls.Add(_confirmPasswordEdit, 0, 11);

            // Verification code label
            var verificationCodeLabel = new NativeLabel
            {
                Text = "Verification Code",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(verificationCodeLabel, 0, 12);

            // Verification code edit
            _verificationCodeEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Height = 38,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    NullText = "Enter verification code",
                    Padding = new Padding(10, 0, 10, 0)
                }
            };
            _verificationCodeEdit.KeyDown += OnKeyDown;
            layout.Controls.Add(_verificationCodeEdit, 0, 13);

            // Spacer
            var spacer5 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer5, 0, 14);

            // Show password checkbox
            _showPasswordCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Height = 28,
                Text = "Show password",
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            _showPasswordCheck.CheckedChanged += (s, e) =>
            {
                var useSystemChar = !_showPasswordCheck.Checked;
                _newPasswordEdit.Properties.UseSystemPasswordChar = useSystemChar;
                _confirmPasswordEdit.Properties.UseSystemPasswordChar = useSystemChar;
            };
            layout.Controls.Add(_showPasswordCheck, 0, 15);

            // Spacer
            var spacer6 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer6, 0, 16);

            // Reset button
            _resetButton = new NativeButton
            {
                Text = "Reset Password",
                Dock = DockStyle.Fill,
                Height = 48,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point),
                Appearance =
                {
                    BackColor = BrandTheme.Danger,
                    ForeColor = System.Drawing.Color.White
                }
            };
            BrandTheme.StyleDangerButton(_resetButton);
            _resetButton.Click += OnResetClick;
            layout.Controls.Add(_resetButton, 0, 17);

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
            layout.Controls.Add(_cancelButton, 0, 18);

            // Spacer
            var spacer7 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            layout.Controls.Add(spacer7, 0, 19);

            // Status label
            _statusLabel = new NativeLabel
            {
                Text = "",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.DangerText },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            layout.Controls.Add(_statusLabel, 0, 20);

            _mainPanel.Controls.Add(layout);

            // Accept/Cancel button wiring
            this.AcceptButton = _resetButton;
            this.CancelButton = _cancelButton;

            // Load users on form load
            this.Load += async (s, e) => await LoadUsersAsync();
        }

        private async Task LoadUsersAsync()
        {
            try
            {
                await RunAsync(async ct =>
                {
                    var users = await _userService.GetAllAsync(ct);
                    _users = users.Where(u => u.IsActive && !u.IsDeleted).OrderBy(u => u.Username).ToList();

                    // Add DisplayName property for lookup
                    var displayList = _users.Select(u => new
                    {
                        Id = u.Id,
                        DisplayName = $"{u.Username} ({u.FullName})"
                    }).ToList();

                    if (InvokeRequired)
                    {
                        Invoke(new Action(() => BindUsers(displayList)));
                    }
                    else
                    {
                        BindUsers(displayList);
                    }
                });
            }
            catch (Exception ex)
            {
                ShowStatus($"Failed to load users: {ex.Message}", true);
            }
        }


        private void BindUsers<T>(IEnumerable<T> users) where T : class
        {
            _userLookup.Properties.DataSource = users;
            _userLookup.Properties.DisplayMember = "DisplayName";
            _userLookup.Properties.ValueMember = "Id";
            _userLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("Username", "Username"));
            _userLookup.Properties.Columns.Add(new NativeLookUpColumnInfo("FullName", "Full Name"));
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OnResetClick(_resetButton, EventArgs.Empty);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
            }
        }

        private async void OnResetClick(object? sender, EventArgs e)
        {
            var userId = _userLookup.EditValue as int?;
            var newPassword = _newPasswordEdit.Text;
            var confirmPassword = _confirmPasswordEdit.Text;

            if (!userId.HasValue)
            {
                ShowStatus("Please select a user", true);
                return;
            }

            int resolvedUserId = userId.Value;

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

            // Verify code matches confirmation (if verification code is required)
            var verificationCode = _verificationCodeEdit.Text;
            if (string.IsNullOrWhiteSpace(verificationCode))
            {
                ShowStatus("Please enter the verification code", true);
                _verificationCodeEdit.Focus();
                return;
            }

            // Prevent admin from resetting their own password through this form
            if (_userSession.IsAuthenticated && resolvedUserId == _userSession.CurrentUser!.Id)
            {
                ShowStatus("Use 'Change Password' to change your own password", true);
                return;
            }

            _resetButton.Enabled = false;
            _cancelButton.Enabled = false;
            _userLookup.Enabled = false;
            _newPasswordEdit.Enabled = false;
            _confirmPasswordEdit.Enabled = false;
            _showPasswordCheck.Enabled = false;
            ShowStatus("Resetting password...", false);

            try
            {
                await RunAsync(async ct =>
                {
                    var success = await _userService.ResetPasswordAsync(resolvedUserId, newPassword, verificationCode, ct);
                    if (!success)
                        throw new InvalidOperationException("User not found or inactive");
                });

                // Success
                var selectedUser = _users.FirstOrDefault(u => u.Id == resolvedUserId);
                ShowStatus($"Password reset for '{selectedUser?.Username}' successfully!", false);
                await Task.Delay(1500);
                this.DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex)
            {
                ShowStatus(ex.Message, true);
            }
            // Intentional broad catch at the UI boundary: unexpected service or
            // repository failures are surfaced to the user instead of crashing the form.
            catch (InvalidOperationException ex)
            {
                Debug.WriteLine($"[ResetPassword] InvalidOperation: {ex}");
                ShowStatus("Invalid request. Please check your input.", true);
            }
            catch (MySqlException ex)
            {
                Debug.WriteLine($"[ResetPassword] MySqlException: {ex}");
                ShowStatus("Database error. Please try again later.", true);
            }
            catch (IOException ex)
            {
                Debug.WriteLine($"[ResetPassword] IOException: {ex}");
                ShowStatus("I/O error. Please try again.", true);
            }
            catch (Exception ex)
            {
                // fallback generic catch that logs and shows user‑friendly message
                Debug.WriteLine($"[ResetPassword] Unexpected error: {ex}");
                ShowStatus("An unexpected error occurred. Please try again later.", true);
            }
            finally
            {
                _resetButton.Enabled = true;
                _cancelButton.Enabled = true;
                _userLookup.Enabled = true;
                _newPasswordEdit.Enabled = true;
                _confirmPasswordEdit.Enabled = true;
                _showPasswordCheck.Enabled = true;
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
