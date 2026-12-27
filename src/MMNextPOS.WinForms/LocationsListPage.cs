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
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS locations page: KPI header (locations, active,
    /// headquarters, total tracked stock value), type / status filters,
    /// location type badge (headquarters / branch), tracked product
    /// count, units on hand and stock value per location from
    /// ProductLocationStocks, plus contact details. Locations with no
    /// per-location tracking rows show "—" rather than a fake zero.
    /// </summary>
    public partial class LocationsListPage : ListPage<Location, ILocationService>
    {
        private NativeComboBoxEdit _typeCombo = null!;
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, (int Products, int Units, decimal Value)> _stockStats = new();
        private bool _suppressFilterEvents;

        public LocationsListPage(ILocationService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Locations";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _typeCombo = CommercialListUi.AddFilterCombo(bar, "Location Type", 220,
                "All", "Headquarters", "Branch / Warehouse");
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _typeCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Locations", BrandTheme.Primary),
                ("Active Locations", BrandTheme.Accent),
                ("Headquarters", BrandTheme.Warning),
                ("Stock Value", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Code / Location Name / City...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _typeCombo.SelectedIndex = 0;
                _statusCombo.SelectedIndex = 0;
            }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Code", "Code", 110),
                CommercialListUi.TextColumn("Name", "Location Name", 230),
                CommercialListUi.TextColumn("LocationType", "Type", 170),
                CommercialListUi.TextColumn("City", "City", 140),
                CommercialListUi.TextColumn("Phone", "Phone", 150),
                CommercialListUi.TextColumn("TrackedProducts", "Products", 110),
                CommercialListUi.TextColumn("UnitsOnHand", "Units On Hand", 140),
                CommercialListUi.MoneyColumn("StockValue", "Stock Value", 150),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Location location) return;
            var tracked = _stockStats.TryGetValue(location.Id, out var stats);
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "LocationType":
                    e.Value = FormLocalizer.Translate(
                        location.IsHeadquarter ? "Headquarters" : "Branch / Warehouse");
                    e.FormattingApplied = true;
                    if (location.IsHeadquarter)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    else
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                    break;
                case "TrackedProducts":
                    e.Value = tracked ? stats.Products.ToString("#,##0") : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "UnitsOnHand":
                    e.Value = tracked ? stats.Units.ToString("#,##0") : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "StockValue":
                    e.Value = tracked ? stats.Value.ToString("#,##0") : "—";
                    e.FormattingApplied = true;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(location.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, location.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Location>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
            await LoadStockStatsAsync(all, cancellationToken);

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(l => l.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(l => l.IsHeadquarter));
                _kpiValues[3].Text = CommercialListUi.Money(_stockStats.Values.Sum(s => s.Value));
            }

            IEnumerable<Location> filtered = all;
            if (_typeCombo.Text == "Headquarters")
                filtered = filtered.Where(l => l.IsHeadquarter);
            else if (_typeCombo.Text == "Branch / Warehouse")
                filtered = filtered.Where(l => !l.IsHeadquarter);
            if (_statusCombo.Text == "Active") filtered = filtered.Where(l => l.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(l => !l.IsActive);
            return filtered.OrderBy(l => l.DisplayOrder).ThenBy(l => l.Name).ToList();
        }

        private async Task LoadStockStatsAsync(List<Location> all, CancellationToken cancellationToken)
        {
            _stockStats = new Dictionary<int, (int, int, decimal)>();
            try
            {
                var stockRepo = _serviceProvider.GetService<IProductLocationStockRepository>();
                var productService = _serviceProvider.GetService<IProductService>();
                if (stockRepo == null || productService == null) return;

                var products = await productService.GetAllAsync(cancellationToken);
                var costByProduct = products.ToDictionary(p => p.Id, p => p.CostPrice ?? 0m);
                foreach (var location in all)
                {
                    var rows = await stockRepo.GetByLocationAsync(location.Id, cancellationToken);
                    if (rows.Count == 0) continue;
                    _stockStats[location.Id] = (
                        rows.Count(r => r.Quantity != 0),
                        rows.Sum(r => r.Quantity),
                        rows.Sum(r => Math.Max(r.Quantity, 0)
                            * (costByProduct.TryGetValue(r.ProductId, out var cost) ? cost : 0m)));
                }
            }
            catch
            {
                // Stock value is display-only; never block the list.
            }
        }

        protected override IQueryable<Location> ApplySearchFilter(
            IQueryable<Location> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(l =>
                (l.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (l.Name ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (l.City ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<LocationEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Location();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Location entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<LocationEditForm>();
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
