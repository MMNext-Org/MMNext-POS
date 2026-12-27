using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Base class for WinForms that need async operations, cancellation handling,
    /// and consistent error/info/confirm dialogs.
    /// Also auto-localizes the form (labels/buttons) via <see cref="FormLocalizer"/>
    /// and re-localizes whenever the UI language changes.
    /// </summary>
    public abstract class AsyncFormBase : Form, IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private bool _disposed;

        protected CancellationToken CancellationToken => _cts.Token;

        protected AsyncFormBase()
        {
            // Ensure the form uses the standard wait cursor handling.
            this.UseWaitCursor = false;
            this.BackColor = BrandTheme.Cream;
            this.ForeColor = BrandTheme.Text;
            this.Font = BrandTheme.BodyFont;
            if (BrandAssets.AppIcon != null)
                this.Icon = BrandAssets.AppIcon;
        }

        private bool _hasLocalized = false;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Localize on Load as well as OnShown: embedded child forms (TopLevel = false)
            // never fire OnShown, so OnLoad guarantees localization runs for them too.
            // Palette defaults for anything the form left unstyled
            // (inputs, plain buttons, labels) before localization swaps
            // fonts for Myanmar, so bold field captions survive it.
            BrandTheme.ApplyDefaultControlStyles(this);
            if (!_hasLocalized)
            {
                _hasLocalized = true;
                FormLocalizer.LanguageChanged -= HandleUiLanguageChanged;
                FormLocalizer.LanguageChanged += HandleUiLanguageChanged;
                FormLocalizer.Localize(this);
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Localize once shown (all controls created by then) and subscribe to
            // language changes for the rest of the form's lifetime.
            if (!_hasLocalized)
            {
                _hasLocalized = true;
                FormLocalizer.LanguageChanged -= HandleUiLanguageChanged;
                FormLocalizer.LanguageChanged += HandleUiLanguageChanged;
                FormLocalizer.Localize(this);
            }
        }

        private void HandleUiLanguageChanged()
        {
            if (_disposed || IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(HandleUiLanguageChanged));
                return;
            }
            FormLocalizer.Localize(this);
        }

        protected async Task RunAsync(Func<CancellationToken, Task> asyncAction)
        {
            try
            {
                SetWaitCursor(true);
                await asyncAction(_cts.Token).ConfigureAwait(true);
            }
            catch (OperationCanceledException) { /* ignore */ }
            catch (Exception ex)
            {
                ShowError(ex.Message);
            }
            finally
            {
                SetWaitCursor(false);
            }
        }

        private ProgressBar? _loadingBar;

        protected void SetWaitCursor(bool wait)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => SetWaitCursor(wait)));
                return;
            }
            this.UseWaitCursor = wait;
            SetLoadingIndicator(wait);
        }

        /// <summary>Thin brand-green marquee bar at the top while async work runs.</summary>
        private void SetLoadingIndicator(bool visible)
        {
            if (visible && _loadingBar == null)
            {
                _loadingBar = new ProgressBar
                {
                    Dock = DockStyle.Top,
                    Height = 5,
                    Style = ProgressBarStyle.Marquee,
                    MarqueeAnimationSpeed = 30,
                    ForeColor = BrandTheme.Primary,
                    BackColor = BrandTheme.CreamAlt
                };
                Controls.Add(_loadingBar);
            }
            if (_loadingBar != null)
            {
                _loadingBar.Visible = visible;
                if (visible) _loadingBar.BringToFront();
            }
        }

        /// <summary>
        /// Show a progress message with a wait cursor.
        /// By default this only shows the wait cursor (non-blocking). Derived forms
        /// can override to update a status bar / progress indicator instead of a modal.
        /// </summary>
        protected virtual void ShowProgress(string message = "Processing...")
        {
            _currentProgressMessage = message;
            SetWaitCursor(true);
        }

        /// <summary>
        /// Hide the progress indicator and restore cursor.
        /// </summary>
        protected void HideProgress()
        {
            _currentProgressMessage = null;
            SetWaitCursor(false);
        }

        private string? _currentProgressMessage;

        /// <summary>
        /// Show a confirmation dialog and return the user's choice.
        /// </summary>
        protected bool ShowConfirm(string message, string caption = "Confirm")
        {
            if (this.InvokeRequired)
            {
                return (bool)Invoke(new Func<string, string, bool>(ShowConfirm), message, caption);
            }
            var result = MessageBox.Show(this, Services.FormLocalizer.TranslateMessage(message), Services.FormLocalizer.Translate(caption), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            return result == DialogResult.Yes;
        }

        /// <summary>
        /// Show an input dialog and return the user's input, or null if cancelled.
        /// </summary>
        protected string? ShowInputBox(string prompt, string title, string defaultValue = "")
        {
            if (this.InvokeRequired)
            {
                return (string?)Invoke(new Func<string, string, string, string?>(ShowInputBox), prompt, title, defaultValue);
            }

            using var form = new Form
            {
                Text = title,
                Size = new Size(400, 180),
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowIcon = false,
                ShowInTaskbar = false,
                KeyPreview = true,
                BackColor = BrandTheme.Cream,
                ForeColor = BrandTheme.Text,
                Font = BrandTheme.BodyFont
            };

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 3,
                Padding = new Padding(20)
            };
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 60));

            var label = new Label
            {
                Text = prompt,
                Dock = DockStyle.Fill,
                AutoSize = false,
                ForeColor = BrandTheme.Text,
                Padding = new Padding(0, 10, 0, 10)
            };
            layout.Controls.Add(label, 0, 0);

            var textEdit = new TextBox
            {
                Dock = DockStyle.Fill,
                Text = defaultValue,
                MaxLength = 500
            };
            BrandTheme.StyleInput(textEdit);
            layout.Controls.Add(textEdit, 0, 1);

            var buttonPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 10, 0, 0)
            };
            var okButton = new Button
            {
                Text = "OK",
                DialogResult = DialogResult.OK,
                Width = 80,
                Height = 48
            };
            var cancelButton = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Width = 80,
                Height = 48
            };
            BrandTheme.StylePrimaryButton(okButton);
            BrandTheme.StyleGhostButton(cancelButton);
            buttonPanel.Controls.Add(cancelButton);
            buttonPanel.Controls.Add(okButton);
            layout.Controls.Add(buttonPanel, 0, 2);

            form.Controls.Add(layout);
            form.AcceptButton = okButton;
            form.CancelButton = cancelButton;

            textEdit.SelectAll();
            textEdit.Focus();

            if (form.ShowDialog(this) == DialogResult.OK)
            {
                return textEdit.Text;
            }
            return null;
        }

        protected void ShowError(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => ShowError(message)));
                return;
            }
            MessageBox.Show(this, Services.FormLocalizer.TranslateMessage(message), Services.FormLocalizer.Translate("Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected void ShowInfo(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => ShowInfo(message)));
                return;
            }
            MessageBox.Show(this, Services.FormLocalizer.TranslateMessage(message), Services.FormLocalizer.Translate("Info"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Prepares this form to be embedded as a child control inside a container
        /// (e.g. a NavigationPage). Sets TopLevel = false, removes the border, and
        /// docks to fill so it sizes with its parent.
        /// </summary>
        public void EmbedInContainer()
        {
            TopLevel = false;
            FormBorderStyle = FormBorderStyle.None;
            Dock = DockStyle.Fill;
        }

        /// <summary>
        /// Cancel any pending async operation.
        /// </summary>
        protected void CancelAsync() => _cts.Cancel();

        // Virtual methods for derived forms to override
        protected virtual bool ValidateForm() => true;

        public virtual void LoadEntityData(object entity) { }

        public virtual void SaveEntityData(object entity) { }

        // Dispose pattern – cancels any pending async work and disposes resources.
        protected override void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    FormLocalizer.LanguageChanged -= HandleUiLanguageChanged;
                    _cts.Cancel();
                    _cts.Dispose();
                }
                _disposed = true;
            }
            base.Dispose(disposing);
        }
    }
}
