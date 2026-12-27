using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS backups page: KPI header (backup plans, active,
    /// never run, failed last run), status/frequency filters and
    /// frequency / last-status / status badges. Create/edit/delete plus
    /// run/history/restore stay inside the backup editor, as before.
    /// </summary>
    public class BackupsListPage : ListPage<BackupSetting, IBackupService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeComboBoxEdit _frequencyCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public BackupsListPage(IBackupService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Backups";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _frequencyCombo = CommercialListUi.AddFilterCombo(bar, "Frequency", 200,
                "All", "Daily", "Weekly", "Monthly", "Manual");
            _frequencyCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Backups", BrandTheme.Primary),
                ("Active Backups", BrandTheme.Accent),
                ("Never Run", BrandTheme.Warning),
                ("Failed Last Run", BrandTheme.Danger));
            _searchBox.Properties.NullValuePrompt = "🔍 Backup Name / Path...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _statusCombo.SelectedIndex = 0;
                _frequencyCombo.SelectedIndex = 0;
            }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Name", "Name", 190),
                CommercialListUi.TextColumn("Frequency", "Frequency", 115),
                CommercialListUi.TextColumn("StorageType", "Storage", 115),
                CommercialListUi.TextColumn("BackupPath", "Backup Path", 230),
                CommercialListUi.TextColumn("RetentionDays", "Retention (d)", 105),
                CommercialListUi.TextColumn("LastRunAt", "Last Run", 155),
                CommercialListUi.TextColumn("LastStatus", "Last Status", 130),
                CommercialListUi.TextColumn("NextRunAt", "Next Run", 155),
                CommercialListUi.TextColumn("IsActive", "Status", 110)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not BackupSetting backup) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "Frequency":
                    e.Value = FormLocalizer.Translate(backup.Frequency);
                    e.FormattingApplied = true;
                    CommercialListUi.Badge(e.CellStyle,
                        string.Equals(backup.Frequency, "Manual", StringComparison.OrdinalIgnoreCase)
                            ? BrandTheme.Warning
                            : BrandTheme.Primary,
                        string.Equals(backup.Frequency, "Manual", StringComparison.OrdinalIgnoreCase)
                            ? BrandTheme.Text
                            : BrandTheme.PrimaryDark);
                    break;
                case "StorageType":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "RetentionDays":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "LastRunAt":
                    e.Value = backup.LastRunAt.HasValue
                        ? backup.LastRunAt.Value.ToString("yyyy-MM-dd HH:mm")
                        : FormLocalizer.Translate("Never Run");
                    e.FormattingApplied = true;
                    if (!backup.LastRunAt.HasValue)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "LastStatus":
                    LastStatusBadge(e, backup.LastStatus);
                    break;
                case "NextRunAt":
                    e.Value = backup.NextRunAt.HasValue
                        ? backup.NextRunAt.Value.ToString("yyyy-MM-dd HH:mm")
                        : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(backup.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, backup.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        private static void LastStatusBadge(DataGridViewCellFormattingEventArgs e, string? status)
        {
            if (string.IsNullOrWhiteSpace(status))
            {
                e.Value = "—";
                e.FormattingApplied = true;
                CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                return;
            }

            e.Value = FormLocalizer.Translate(status);
            e.FormattingApplied = true;
            switch (status)
            {
                case "Success":
                    CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                    break;
                case "Failed":
                    CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    break;
                case "Running":
                    CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    break;
                default:
                    CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                    break;
            }
        }

        protected override async Task<IEnumerable<BackupSetting>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(b => b.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(b => b.LastRunAt == null));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(b =>
                    string.Equals(b.LastStatus, "Failed", StringComparison.OrdinalIgnoreCase)));
            }

            IEnumerable<BackupSetting> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(b => b.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(b => !b.IsActive);
            if (_frequencyCombo.Text != "All")
                filtered = filtered.Where(b => string.Equals(
                    b.Frequency, _frequencyCombo.Text, StringComparison.OrdinalIgnoreCase));
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            var entity = new BackupSetting();
            using var form = new BackupEditForm(entity, _service);
            if (form.ShowDialog(this) != DialogResult.OK)
                return;

            form.SaveEntityData(entity);
            await RunAsync(async ct =>
            {
                await _service.AddAsync(entity, ct);
                await LoadAsync(ct);
            });
        }

        protected override async Task OnEditAsync(BackupSetting entity)
        {
            using var form = new BackupEditForm(entity, _service);
            if (form.ShowDialog(this) != DialogResult.OK)
                return;

            form.SaveEntityData(entity);
            await RunAsync(async ct =>
            {
                await _service.UpdateAsync(entity, ct);
                await LoadAsync(ct);
            });
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
