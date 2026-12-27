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
    /// Commercial POS remote warehouses page: KPI header (warehouses,
    /// active, synced recently, never synced), status filter,
    /// connection badge derived from the last sync time (synced /
    /// stale / never synced / inactive) and last-sync age. The API key
    /// is never shown in the grid.
    /// </summary>
    public partial class RemoteWarehousesListPage : ListPage<RemoteWarehouse, IRemoteWarehouseService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public RemoteWarehousesListPage(IRemoteWarehouseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Remote Warehouses";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 230,
                "All", "Active", "Inactive", "Never Synced", "Stale Sync");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Remote Warehouses", BrandTheme.Primary),
                ("Active", BrandTheme.Accent),
                ("Synced (24h)", BrandTheme.Warning),
                ("Never Synced", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Code / Warehouse Name / API URL...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try { _statusCombo.SelectedIndex = 0; }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Code", "Code", 120),
                CommercialListUi.TextColumn("Name", "Warehouse Name", 240),
                CommercialListUi.TextColumn("Connection", "Connection", 170),
                CommercialListUi.TextColumn("ApiUrl", "API URL", 300),
                CommercialListUi.TextColumn("ContactInfo", "Contact", 200),
                CommercialListUi.TextColumn("LastSyncAt", "Last Sync", 200),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private static string ConnectionState(RemoteWarehouse warehouse)
        {
            if (!warehouse.IsActive) return "Inactive";
            if (warehouse.LastSyncAt == null) return "Never Synced";
            return DateTime.UtcNow - warehouse.LastSyncAt.Value <= TimeSpan.FromHours(24)
                ? "Synced"
                : "Stale Sync";
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not RemoteWarehouse warehouse) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Connection":
                    var state = ConnectionState(warehouse);
                    e.Value = FormLocalizer.Translate(state);
                    e.FormattingApplied = true;
                    switch (state)
                    {
                        case "Synced":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Stale Sync":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        case "Never Synced":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.StatusBadge(e.CellStyle, "Inactive");
                            break;
                    }
                    break;
                case "LastSyncAt":
                    if (warehouse.LastSyncAt is DateTime lastSync)
                    {
                        var age = DateTime.UtcNow - lastSync;
                        var ageText = age.TotalMinutes < 60
                            ? $"{(int)age.TotalMinutes}m ago"
                            : age.TotalHours < 48
                                ? $"{(int)age.TotalHours}h ago"
                                : $"{(int)age.TotalDays}d ago";
                        e.Value = $"{lastSync.ToLocalTime():yyyy-MM-dd HH:mm} ({ageText})";
                        if (age > TimeSpan.FromHours(24) && e.CellStyle != null)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    else
                    {
                        e.Value = FormLocalizer.Translate("Never Synced");
                    }
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(warehouse.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, warehouse.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<RemoteWarehouse>> GetItemsAsync(CancellationToken cancellationToken)
        {
            // GetAll (not GetActive) so inactive warehouses stay visible
            // and filterable instead of silently disappearing.
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(w => w.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(w => ConnectionState(w) == "Synced"));
                _kpiValues[3].Text = CommercialListUi.Count(
                    all.Count(w => w.IsActive && w.LastSyncAt == null));
            }

            IEnumerable<RemoteWarehouse> filtered = all;
            filtered = _statusCombo.Text switch
            {
                "Active" => filtered.Where(w => w.IsActive),
                "Inactive" => filtered.Where(w => !w.IsActive),
                "Never Synced" => filtered.Where(w => ConnectionState(w) == "Never Synced"),
                "Stale Sync" => filtered.Where(w => ConnectionState(w) == "Stale Sync"),
                _ => filtered
            };
            return filtered.OrderBy(w => w.Name).ToList();
        }

        protected override IQueryable<RemoteWarehouse> ApplySearchFilter(
            IQueryable<RemoteWarehouse> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(w =>
                (w.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (w.Name ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (w.ApiUrl ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<RemoteWarehouseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new RemoteWarehouse();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(RemoteWarehouse entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<RemoteWarehouseEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                await _service.UpdateAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
