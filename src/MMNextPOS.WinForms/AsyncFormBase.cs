using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using DevExpress.XtraEditors;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Base class for WinForms that need async operations, cancellation handling,
    /// and consistent error/info/confirm dialogs.
    /// Also auto-localizes the form (labels/buttons) via <see cref="FormLocalizer"/>
    /// and re-localizes whenever the UI language changes.
    /// </summary>
    public abstract class AsyncFormBase : XtraForm, IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private bool _disposed;

        protected CancellationToken CancellationToken => _cts.Token;

        protected AsyncFormBase()
        {
            // Ensure the form uses the standard wait cursor handling.
            this.UseWaitCursor = false;
        }

        private bool _hasLocalized = false;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            // Localize on Load as well as OnShown: embedded child forms (TopLevel = false)
            // never fire OnShown, so OnLoad guarantees localization runs for them too.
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

        protected void SetWaitCursor(bool wait)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => SetWaitCursor(wait)));
                return;
            }
            this.UseWaitCursor = wait;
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
            var result = XtraMessageBox.Show(this, message, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            return result == DialogResult.Yes;
        }

        protected void ShowError(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => ShowError(message)));
                return;
            }
            XtraMessageBox.Show(this, message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        protected void ShowInfo(string message)
        {
            if (this.InvokeRequired)
            {
                this.Invoke(new Action(() => ShowInfo(message)));
                return;
            }
            XtraMessageBox.Show(this, message, "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
