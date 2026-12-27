using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Editor for a backup setting. Also exposes run backup, history and
    /// restore actions for settings that are already saved.
    /// </summary>
    public class BackupEditForm : EditFormBase
    {
        private readonly BackupSetting _setting;
        private readonly IBackupService _service;
        private readonly bool _isNew;

        private NativeTextEdit _nameEdit = null!;
        private NativeTextEdit _descriptionEdit = null!;
        private NativeComboBoxEdit _frequencyCombo = null!;
        private NativeTextEdit _executionTimeEdit = null!;
        private NativeSpinEdit _retentionDaysEdit = null!;
        private NativeTextEdit _backupPathEdit = null!;
        private NativeComboBoxEdit _storageTypeCombo = null!;
        private NativeCheckEdit _includeDatabaseCheck = null!;
        private NativeCheckEdit _includeFilesCheck = null!;
        private NativeCheckEdit _includeLogsCheck = null!;
        private NativeCheckEdit _includeImagesCheck = null!;
        private NativeCheckEdit _compressBackupCheck = null!;
        private NativeCheckEdit _encryptBackupCheck = null!;
        private NativeTextEdit _encryptionPasswordEdit = null!;
        private NativeCheckEdit _isActiveCheck = null!;

        private NativeButton _runButton = null!;
        private NativeButton _historyButton = null!;
        private NativeButton _restoreButton = null!;

        private bool _busy;
        private bool _dirty;

        public BackupEditForm(BackupSetting setting, IBackupService service)
        {
            _setting = setting ?? new BackupSetting();
            _service = service ?? throw new ArgumentNullException(nameof(service));
            _isNew = _setting.Id == 0;

            InitializeComponent();
            LoadEntityData(_setting);
        }

        private void InitializeComponent()
        {
            Text = _isNew ? "New Backup Setting" : "Edit Backup Setting";
            Size = new Size(640, 760);
            MinimumSize = new Size(600, 620);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScroll = true;

            // Action toolbar (run/history/restore only make sense once saved)
            var toolbar = new NativePanel
            {
                Dock = DockStyle.Top,
                Height = 52,
                BorderStyle = BorderStyle.None
            };
            _runButton = new NativeButton { Text = "Run Backup", Width = 110, Height = 48, Location = new Point(10, 10), Enabled = !_isNew };
            _runButton.Click += async (s, e) => await RunBackupAsync();
            _historyButton = new NativeButton { Text = "History", Width = 100, Height = 48, Location = new Point(130, 10), Enabled = !_isNew };
            _historyButton.Click += async (s, e) => await ShowHistoryAsync();
            _restoreButton = new NativeButton { Text = "Restore", Width = 100, Height = 48, Location = new Point(240, 10), Enabled = !_isNew };
            _restoreButton.Click += async (s, e) => await RestoreAsync();
            toolbar.Controls.Add(_runButton);
            toolbar.Controls.Add(_historyButton);
            toolbar.Controls.Add(_restoreButton);
            Controls.Add(toolbar);

            var mainLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 16,
                Padding = new Padding(20)
            };
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 170));
            mainLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 15; i++)
                mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            int row = 0;

            mainLayout.Controls.Add(CreateLabel("Name *:"), 0, row);
            _nameEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 100 } };
            _nameEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_nameEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Description:"), 0, row);
            _descriptionEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            mainLayout.Controls.Add(_descriptionEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Frequency:"), 0, row);
            _frequencyCombo = CreateCombo(new[] { "Daily", "Weekly", "Monthly", "Manual" });
            mainLayout.Controls.Add(_frequencyCombo, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Execution Time (HH:mm):"), 0, row);
            _executionTimeEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 5 } };
            _executionTimeEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_executionTimeEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Retention Days:"), 0, row);
            _retentionDaysEdit = new NativeSpinEdit { Dock = DockStyle.Fill, Properties = { MinValue = 1, MaxValue = 3650, IsFloatValue = false } };
            mainLayout.Controls.Add(_retentionDaysEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Backup Path:"), 0, row);
            _backupPathEdit = new NativeTextEdit { Dock = DockStyle.Fill, Properties = { MaxLength = 500 } };
            _backupPathEdit.EditValueChanged += (s, e) => ValidateForm();
            mainLayout.Controls.Add(_backupPathEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Storage Type:"), 0, row);
            // Only Local is implemented by BackupService; offering
            // FTP/S3/... silently wrote the backup to a local path.
            _storageTypeCombo = CreateCombo(new[] { "Local" });
            mainLayout.Controls.Add(_storageTypeCombo, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Include Database:"), 0, row);
            // The database dump is always included by BackupService.
            _includeDatabaseCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Checked = true,
                Enabled = false,
                ToolTip = "The database is always included in the backup."
            };
            mainLayout.Controls.Add(_includeDatabaseCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Include Files:"), 0, row);
            _includeFilesCheck = new NativeCheckEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_includeFilesCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Include Logs:"), 0, row);
            _includeLogsCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Enabled = false,
                ToolTip = "Not supported yet: logs are not included in the backup."
            };
            mainLayout.Controls.Add(_includeLogsCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Include Images:"), 0, row);
            _includeImagesCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Enabled = false,
                ToolTip = "Not supported yet: images are not included in the backup."
            };
            mainLayout.Controls.Add(_includeImagesCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Compress Backup:"), 0, row);
            // Backups are always written as a zip archive.
            _compressBackupCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Checked = true,
                Enabled = false,
                ToolTip = "Backups are always compressed (zip)."
            };
            mainLayout.Controls.Add(_compressBackupCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Encrypt Backup:"), 0, row);
            _encryptBackupCheck = new NativeCheckEdit
            {
                Dock = DockStyle.Fill,
                Enabled = false,
                ToolTip = "Not supported yet: backups are not encrypted. Keep the backup folder secure."
            };
            mainLayout.Controls.Add(_encryptBackupCheck, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Encryption Password:"), 0, row);
            _encryptionPasswordEdit = new NativeTextEdit
            {
                Dock = DockStyle.Fill,
                Enabled = false,
                Properties = { MaxLength = 100, PasswordChar = '*' }
            };
            mainLayout.Controls.Add(_encryptionPasswordEdit, 1, row++);

            mainLayout.Controls.Add(CreateLabel("Active:"), 0, row);
            _isActiveCheck = new NativeCheckEdit { Dock = DockStyle.Fill };
            mainLayout.Controls.Add(_isActiveCheck, 1, row++);

            ContentPanel.Controls.Add(mainLayout);

            // Track unsaved edits: Run/Restore act on the last saved
            // setting, so the user must be warned before they run.
            foreach (var edit in new NativeTextEdit[]
                     { _nameEdit, _descriptionEdit, _executionTimeEdit, _backupPathEdit })
                edit.EditValueChanged += (s, e) => _dirty = true;
            _frequencyCombo.EditValueChanged += (s, e) => _dirty = true;
            _retentionDaysEdit.EditValueChanged += (s, e) => _dirty = true;
            _includeFilesCheck.EditValueChanged += (s, e) => _dirty = true;
            _isActiveCheck.EditValueChanged += (s, e) => _dirty = true;
        }

        protected override bool ValidateForm()
        {
            // The name becomes part of the backup file name and the
            // restore search pattern: reject path/wildcard characters.
            var name = _nameEdit.Text.Trim();
            bool isValid = name.Length > 0 &&
                           name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                           !name.Contains('*') && !name.Contains('?');

            // An empty path silently fell back to the temp folder.
            if (string.IsNullOrWhiteSpace(_backupPathEdit.Text))
                isValid = false;

            if (_retentionDaysEdit.Value < 1)
                isValid = false;

            var timeParts = _executionTimeEdit.Text.Trim().Split(':');
            if (timeParts.Length == 2 &&
                int.TryParse(timeParts[0], out var hour) &&
                int.TryParse(timeParts[1], out var minute) &&
                hour >= 0 && hour <= 23 && minute >= 0 && minute <= 59)
            {
                _executionTimeEdit.Properties.Appearance.BorderColor = BrandTheme.Border;
            }
            else
            {
                isValid = false;
                _executionTimeEdit.Properties.Appearance.BorderColor = BrandTheme.Danger;
            }

            _okButton.Enabled = isValid;
            return isValid;
        }

        public override void LoadEntityData(object entity)
        {
            if (entity is not BackupSetting setting)
                throw new ArgumentException("Expected a BackupSetting.", nameof(entity));
            _nameEdit.Text = setting.Name ?? string.Empty;
            _descriptionEdit.Text = setting.Description ?? string.Empty;
            SelectByText(_frequencyCombo, setting.Frequency);
            // Total hours, not the Hours component: a stored value
            // outside 00:00-23:59 must show up invalid, not wrap.
            _executionTimeEdit.Text =
                $"{(int)setting.ExecutionTime.TotalHours:00}:{Math.Abs(setting.ExecutionTime.Minutes):00}";
            _retentionDaysEdit.Value = setting.RetentionDays;
            _backupPathEdit.Text = setting.BackupPath ?? string.Empty;
            SelectByText(_storageTypeCombo, setting.StorageType);
            _includeDatabaseCheck.Checked = true;
            _includeFilesCheck.Checked = setting.IncludeFiles;
            _includeLogsCheck.Checked = false;
            _includeImagesCheck.Checked = false;
            _compressBackupCheck.Checked = true;
            // Encryption is not implemented; never present it as on,
            // and never load a stored password back into the form.
            _encryptBackupCheck.Checked = false;
            _encryptionPasswordEdit.Text = string.Empty;
            _isActiveCheck.Checked = setting.IsActive;

            _dirty = false;
            ValidateForm();
        }

        public override void SaveEntityData(object entity)
        {
            if (entity is not BackupSetting setting)
                throw new ArgumentException("Expected a BackupSetting.", nameof(entity));
            setting.Name = _nameEdit.Text.Trim();
            setting.Description = _descriptionEdit.Text.Trim();
            setting.Frequency = string.IsNullOrWhiteSpace(_frequencyCombo.Text) ? "Daily" : _frequencyCombo.Text;

            if (TimeSpan.TryParse(_executionTimeEdit.Text.Trim(), out var executionTime))
                setting.ExecutionTime = executionTime;

            setting.RetentionDays = (int)_retentionDaysEdit.Value;
            setting.BackupPath = _backupPathEdit.Text.Trim();
            setting.StorageType = "Local";
            setting.IncludeDatabase = true;
            setting.IncludeFiles = _includeFilesCheck.Checked;
            setting.IncludeLogs = false;
            setting.IncludeImages = false;
            setting.CompressBackup = true;
            // Not implemented in BackupService: do not persist a
            // false promise (or a plain-text password) for it.
            setting.EncryptBackup = false;
            setting.EncryptionPassword = string.Empty;
            setting.IsActive = _isActiveCheck.Checked;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            if (IsDisposed) return;
            _runButton.Enabled = !busy && !_isNew;
            _historyButton.Enabled = !busy && !_isNew;
            _restoreButton.Enabled = !busy && !_isNew;
            _okButton.Enabled = !busy && ValidateForm();
            SetWaitCursor(busy);
        }

        private bool ConfirmUnsavedChanges(string action)
        {
            return !_dirty || ShowConfirm(
                $"You have unsaved changes. {action} uses the last saved setting, " +
                "not the values on this form. Continue?",
                "Unsaved Changes");
        }

        private async Task RunBackupAsync()
        {
            if (_isNew || _busy) return;
            if (!ConfirmUnsavedChanges("Run Backup")) return;
            SetBusy(true);
            try
            {
                var ok = await _service.RunBackupAsync(_setting.Id, CancellationToken);
                if (!IsDisposed)
                    ShowInfo(ok
                        ? "Backup completed successfully."
                        : "Backup failed. Check the setting's last status for details.");
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Backup failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task ShowHistoryAsync()
        {
            if (_isNew || _busy) return;
            SetBusy(true);
            try
            {
                var history = await _service.GetBackupHistoryAsync(_setting.Id, 50, CancellationToken);
                if (history == null || history.Count == 0)
                {
                    if (!IsDisposed)
                        ShowInfo("No backup history yet.");
                    return;
                }

                var sb = new StringBuilder();
                foreach (var result in history.OrderByDescending(h => h.StartedAt).Take(20))
                {
                    sb.AppendLine($"{result.StartedAt:yyyy-MM-dd HH:mm} | {result.Status} | " +
                                  $"{(result.BackupSizeBytes > 0 ? $"{result.BackupSizeBytes / 1024.0 / 1024.0:F1} MB | " : string.Empty)}{result.FilePath}");
                    if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
                        sb.AppendLine($"   Error: {result.ErrorMessage}");
                }

                if (!IsDisposed)
                    ShowInfo("Recent backups:\n\n" + sb);
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Failed to load history: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RestoreAsync()
        {
            if (_isNew || _busy) return;
            if (!ConfirmUnsavedChanges("Restore")) return;
            // BackupService.RestoreAsync restores into a scratch
            // database and verifies it; it does not overwrite the
            // live data. Say so instead of promising a full restore.
            if (!ShowConfirm(
                    "Verify the latest backup for this setting? It is restored into a " +
                    "separate scratch database for checking; current data is not overwritten.",
                    "Confirm Restore"))
                return;

            SetBusy(true);
            try
            {
                var ok = await _service.RestoreAsync(_setting.Id, restorePoint: null, CancellationToken);
                if (!IsDisposed)
                    ShowInfo(ok
                        ? "Backup verified successfully (scratch restore). Current data was not changed."
                        : "Restore verification failed. See the log for details.");
            }
            catch (OperationCanceledException)
            {
                // Form closing; nothing to show.
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                    ShowError($"Restore failed: {ex.Message}");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private static NativeComboBoxEdit CreateCombo(string[] items)
        {
            var combo = new NativeComboBoxEdit
            {
                Dock = DockStyle.Fill,
                Properties = { TextEditStyle = NativeTextEditStyle.DisableTextEditor }
            };
            combo.Properties.Items.AddRange(items);
            return combo;
        }

        private static void SelectByText(NativeComboBoxEdit combo, string value)
        {
            for (int i = 0; i < combo.Properties.Items.Count; i++)
            {
                if (string.Equals(combo.Properties.Items[i]?.ToString(), value, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedIndex = i;
                    return;
                }
            }
            combo.SelectedIndex = combo.Properties.Items.Count > 0 ? 0 : -1;
        }

        private static NativeLabel CreateLabel(string text)
        {
            return new NativeLabel
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSizeMode = NativeLabelAutoSizeMode.None,
                Appearance = { TextOptions = { HAlignment = NativeHorzAlignment.Far } },
                Padding = new Padding(0, 0, 10, 0)
            };
        }
    }
}
