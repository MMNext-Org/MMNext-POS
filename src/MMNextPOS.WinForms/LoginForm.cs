using System;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Web.WebView2.WinForms;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Login form with native WinForms styling, Turnstile bot protection, and async authentication.
    /// </summary>
    public partial class LoginForm : AsyncFormBase
    {
        private readonly IUserService _userService;
        private readonly IUserSession _userSession;
        private readonly IUserRoleService _userRoleService;
        private readonly IRoleService _roleService;
        private readonly ITurnstileVerificationService _turnstileService;
        private readonly IConfiguration _configuration;
        private readonly IPosAuthService? _posAuthService;

        // UI Controls
        private NativeLabel _titleLabel = null!;
        private NativeLabel _subtitleLabel = null!;
        private NativeTextEdit _usernameEdit = null!;
        private NativeTextEdit _passwordEdit = null!;
        private NativeCheckEdit _rememberMeCheck = null!;
        private NativeButton _loginButton = null!;
        private NativeButton _pinLoginButton = null!;
        private NativeButton _cancelButton = null!;
        private NativeLabel _versionLabel = null!;
        private NativeLabel _statusLabel = null!;

        // Turnstile WebView2
        private WebView2? _turnstileWebView;
        private string _turnstileToken = string.Empty;
        private bool _turnstileCompleted = false;
        private bool _turnstileEnabled = false;

        public LoginForm(
            IUserService userService,
            IUserSession userSession,
            IUserRoleService userRoleService,
            IRoleService roleService,
            ITurnstileVerificationService turnstileService,
            IConfiguration configuration,
            IPosAuthService? posAuthService = null)
        {
            _userService = userService ?? throw new ArgumentNullException(nameof(userService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
            _userRoleService = userRoleService ?? throw new ArgumentNullException(nameof(userRoleService));
            _roleService = roleService ?? throw new ArgumentNullException(nameof(roleService));
            _turnstileService = turnstileService ?? throw new ArgumentNullException(nameof(turnstileService));
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _posAuthService = posAuthService;

            // Determine whether Turnstile is enabled before building UI, so we can
            // omit the WebView2 control entirely when no valid site key is configured.
            _turnstileEnabled = IsTurnstileEnabled();

            InitializeComponent();
            _ = InitializeTurnstileAsync();
        }

        private bool IsTurnstileEnabled()
        {
            var siteKey = _configuration["Cloudflare:Turnstile:SiteKey"];
            return !string.IsNullOrWhiteSpace(siteKey) && siteKey != "YOUR_SITE_KEY";
        }

        private async Task InitializeTurnstileAsync()
        {
            if (!_turnstileEnabled)
            {
                System.Diagnostics.Debug.WriteLine("Turnstile disabled: no valid Cloudflare site key configured.");
                return;
            }

            var siteKey = GetSiteKeyFromConfig();

            try
            {
                // Ensure WebView2 runtime is available
                await _turnstileWebView!.EnsureCoreWebView2Async(null);

                // Build Turnstile widget HTML with SiteKey from config
                var html = $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset='utf-8'>
    <script src='https://challenges.cloudflare.com/turnstile/v0/api.js' async defer></script>
    <style>
        body {{ margin: 0; padding: 10px; font-family: 'Segoe UI', sans-serif; background: #f8f9fa; }}
        .container {{ display: flex; flex-direction: column; align-items: center; justify-content: center; height: 100vh; }}
        .turnstile-box {{ margin-bottom: 15px; }}
        .status {{ font-size: 12px; color: #666; }}
    </style>
</head>
<body>
    <div class='container'>
        <div class='turnstile-box'>
            <div class='cf-turnstile' data-sitekey='{siteKey}' data-callback='turnstileCallback' data-theme='light'></div>
        </div>
        <div class='status' id='status'>Verifying...</div>
    </div>
    <script>
        function turnstileCallback(token) {{
            window.chrome.webview.postMessage(JSON.stringify({{ action: 'turnstile_token', token: token }}));
            document.getElementById('status').innerText = 'Verification complete';
            document.getElementById('status').style.color = '#28a745';
        }}
    </script>
</body>
</html>";

                _turnstileWebView.CoreWebView2.NavigateToString(html);
                _turnstileWebView.WebMessageReceived += OnTurnstileMessageReceived;
            }
            catch (Exception ex)
            {
                // WebView2 not available - fall back to simplified verification
                System.Diagnostics.Debug.WriteLine($"Turnstile WebView2 init failed: {ex.Message}");
            }
        }

        private string GetSiteKeyFromConfig()
        {
            return _configuration["Cloudflare:Turnstile:SiteKey"] ?? string.Empty;
        }

        private void OnTurnstileMessageReceived(object? sender, Microsoft.Web.WebView2.Core.CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                var message = e.WebMessageAsJson;
                var doc = System.Text.Json.JsonDocument.Parse(message);
                if (doc.RootElement.TryGetProperty("action", out var actionProp) &&
                    actionProp.GetString() == "turnstile_token" &&
                    doc.RootElement.TryGetProperty("token", out var tokenProp))
                {
                    _turnstileToken = tokenProp.GetString() ?? string.Empty;
                    _turnstileCompleted = true;
                }
            }
            catch
            {
                // Ignore parsing errors
            }
        }

        private void InitializeComponent()
        {
            // Form setup
            this.Text = "MMNext POS - Login";
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;
            this.Size = new System.Drawing.Size(500, 740);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.MinimumSize = new System.Drawing.Size(440, 560);
            this.ShowIcon = true;
            this.ShowInTaskbar = true;
            this.KeyPreview = true;

            // Centered rounded card on the cream background.
            var outer = new NativePanel
            {
                Dock = DockStyle.Fill,
                BackColor = BrandTheme.Cream,
                Padding = new Padding(36, 28, 36, 24)
            };
            var card = new CardPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(36, 28, 36, 20)
            };
            outer.Controls.Add(card);

            // Main layout using TableLayoutPanel for proper control ordering
            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 14 // Will adjust dynamically
            };
            card.Controls.Add(mainLayout);

            int row = 0;

            // Brand logo
            var logoBox = BrandAssets.CreateLogoBox(96);
            logoBox.Dock = DockStyle.Fill;
            mainLayout.Controls.Add(logoBox, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));

            // Title
            _titleLabel = new NativeLabel
            {
                Text = "MMNext POS",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.Text },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 24F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_titleLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));

            // Subtitle
            _subtitleLabel = new NativeLabel
            {
                Text = "Please sign in to continue",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.MutedText },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_subtitleLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

            // Accent rule under the subtitle, centered by side padding.
            var accentHost = new NativePanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(120, 2, 120, 0),
                BackColor = BrandTheme.Surface
            };
            accentHost.Controls.Add(BrandTheme.CreateAccentBar());
            mainLayout.Controls.Add(accentHost, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 12));

            // Spacer
            var spacer1 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            mainLayout.Controls.Add(spacer1, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

            // Turnstile WebView2 (Bot protection) — only added when a valid site key is configured.
            if (_turnstileEnabled)
            {
                _turnstileWebView = new WebView2
                {
                    Dock = DockStyle.Fill,
                    Visible = true
                };
                mainLayout.Controls.Add(_turnstileWebView, 0, row++);
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 120));

                // Spacer after Turnstile
                var turnstileSpacer = new NativePanel
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None
                };
                mainLayout.Controls.Add(turnstileSpacer, 0, row++);
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));
            }

            // Username label
            var usernameLabel = new NativeLabel
            {
                Text = "Username",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { ForeColor = BrandTheme.Text },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(usernameLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            // Username edit
            _usernameEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    Padding = new Padding(10, 0, 10, 0),
                    NullValuePrompt = "Enter your username",
                    NullValuePromptShowForEmptyValue = true
                }
            };
            BrandTheme.StyleInput(_usernameEdit);
            _usernameEdit.KeyDown += OnKeyDown;
            mainLayout.Controls.Add(_usernameEdit, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            // Spacer
            var spacer2 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            mainLayout.Controls.Add(spacer2, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 15));

            // Password label
            var passwordLabel = new NativeLabel
            {
                Text = "Password",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { ForeColor = BrandTheme.Text },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(passwordLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

            // Password edit
            _passwordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point),
                Properties =
                {
                    AutoHeight = false,
                    PasswordChar = '●',
                    Padding = new Padding(10, 0, 10, 0),
                    NullValuePrompt = "Enter your password",
                    NullValuePromptShowForEmptyValue = true,
                    UseSystemPasswordChar = true
                }
            };
            BrandTheme.StyleInput(_passwordEdit);
            _passwordEdit.KeyDown += OnKeyDown;
            mainLayout.Controls.Add(_passwordEdit, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));

            // Spacer
            var spacer3 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            mainLayout.Controls.Add(spacer3, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 10));

            // Remember me checkbox
            _rememberMeCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Text = "Remember me",
                BackColor = BrandTheme.Surface,
                ForeColor = BrandTheme.Text,
                Cursor = Cursors.Hand,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_rememberMeCheck, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

            // Spacer
            var spacer4 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            mainLayout.Controls.Add(spacer4, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

            // Login button
            _loginButton = new NativeButton
            {
                Text = "Sign In",
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 12F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point)
            };
            BrandTheme.StylePrimaryButton(_loginButton);
            _loginButton.Click += OnLoginClick;
            mainLayout.Controls.Add(_loginButton, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));

            // Cashier PIN login (fast till sign-in, POS standard)
            _pinLoginButton = new NativeButton
            {
                Text = "Cashier PIN Login",
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 11F, System.Drawing.FontStyle.Bold, System.Drawing.GraphicsUnit.Point),
                Visible = _posAuthService != null
            };
            BrandTheme.StyleSecondaryButton(_pinLoginButton);
            _pinLoginButton.Click += OnPinLoginClick;
            mainLayout.Controls.Add(_pinLoginButton, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, _posAuthService != null ? 42 : 0));

            // Cancel button
            _cancelButton = new NativeButton
            {
                Text = "Cancel",
                Dock = DockStyle.Fill,
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 10F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            BrandTheme.StyleGhostButton(_cancelButton);
            _cancelButton.Click += (s, e) => this.DialogResult = DialogResult.Cancel;
            mainLayout.Controls.Add(_cancelButton, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));

            // Spacer
            var spacer5 = new NativePanel
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None
            };
            mainLayout.Controls.Add(spacer5, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));

            // Status label (for error messages)
            _statusLabel = new NativeLabel
            {
                Text = "",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.Danger },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 9F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_statusLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

            // Version label at bottom - flexible row to push it to bottom
            _versionLabel = new NativeLabel
            {
                Text = "Version 1.0.0",
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Dock = DockStyle.Fill,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Center }, ForeColor = BrandTheme.MutedText },
                Font = new System.Drawing.Font(BrandTheme.FontFamily, 8F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point)
            };
            mainLayout.Controls.Add(_versionLabel, 0, row++);
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); // Flexible spacer
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));

            this.Controls.Add(outer);

            // Focus username field on load
            this.Load += (s, e) => _usernameEdit.Focus();
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                OnLoginClick(_loginButton, EventArgs.Empty);
            }
            else if (e.KeyCode == Keys.Escape)
            {
                this.DialogResult = DialogResult.Cancel;
            }
        }

        private async void OnLoginClick(object? sender, EventArgs e)
        {
            var username = _usernameEdit.Text?.Trim();
            var password = _passwordEdit.Text;

            if (string.IsNullOrWhiteSpace(username))
            {
                ShowStatus("Please enter your username", true);
                _usernameEdit.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(password))
            {
                ShowStatus("Please enter your password", true);
                _passwordEdit.Focus();
                return;
            }

            // Verify Turnstile token (bot protection) — only when Turnstile is enabled.
            if (_turnstileEnabled && (string.IsNullOrWhiteSpace(_turnstileToken) || !_turnstileCompleted))
            {
                ShowStatus("Please complete the security verification", true);
                return;
            }

            // Only verify when Turnstile is enabled. When no site key is
            // configured the widget is hidden and there is no token, so
            // verifying would always fail and block every login.
            var isValid = !_turnstileEnabled || await _turnstileService.VerifyAsync(_turnstileToken);
            if (!isValid)
            {
                ShowStatus("Security verification failed. Please try again.", true);
                // Reset Turnstile for retry
                _turnstileToken = string.Empty;
                _turnstileCompleted = false;
                await Task.Delay(500);
                await InitializeTurnstileAsync();
                return;
            }

            _loginButton.Text = "Signing in…";
            _loginButton.Enabled = false;
            _cancelButton.Enabled = false;
            _usernameEdit.Enabled = false;
            _passwordEdit.Enabled = false;
            _rememberMeCheck.Enabled = false;
            ShowStatus("Signing in...", false);
            SetWaitCursor(true);

            try
            {
                // Authenticate the user. A null result means invalid credentials.
                var user = await _userService.AuthenticateAsync(username, password, CancellationToken);

                if (user == null)
                {
                    ShowStatus("Invalid username or password", true);
                    _passwordEdit.Text = "";
                    _passwordEdit.Focus();
                    return;
                }

                // Resolve the user's roles and populate the session.
                _userSession.CurrentUser = user;
                var roles = await _userService.GetUserRolesAsync(user.Id, CancellationToken);
                _userSession.Roles = roles;

                this.DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                // Ignore
            }
            catch (Exception ex)
            {
                ShowStatus($"Login failed: {ex.Message}", true);
            }
            finally
            {
                SetWaitCursor(false);
                _loginButton.Text = "Sign In";
                _loginButton.Enabled = true;
                _cancelButton.Enabled = true;
                _usernameEdit.Enabled = true;
                _passwordEdit.Enabled = true;
                _rememberMeCheck.Enabled = true;
            }
        }

        private async void OnPinLoginClick(object? sender, EventArgs e)
        {
            if (_posAuthService == null) return;
            using var dialog = new PinPadDialog(_usernameEdit.Text?.Trim());
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            _pinLoginButton.Enabled = false;
            _loginButton.Enabled = false;
            ShowStatus("Signing in with PIN...", false);
            SetWaitCursor(true);
            try
            {
                var user = await _posAuthService.AuthenticateByPinAsync(dialog.Username, dialog.Pin, CancellationToken);
                if (user == null)
                {
                    // One generic message: wrong PIN, unset PIN and lockout
                    // must look identical so usernames cannot be probed.
                    ShowStatus("Invalid username or PIN (PIN may be locked after repeated failures)", true);
                    return;
                }
                _userSession.CurrentUser = user;
                var roles = await _userService.GetUserRolesAsync(user.Id, CancellationToken);
                _userSession.Roles = roles;
                this.DialogResult = DialogResult.OK;
            }
            catch (OperationCanceledException)
            {
                // Ignore
            }
            catch (Exception ex)
            {
                ShowStatus($"PIN login failed: {ex.Message}", true);
            }
            finally
            {
                SetWaitCursor(false);
                _pinLoginButton.Enabled = true;
                _loginButton.Enabled = true;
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
            _statusLabel.Appearance.ForeColor = isError ? BrandTheme.Danger : BrandTheme.Primary;
        }
    }
}
