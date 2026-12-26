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
    /// Commercial POS units page: KPI header (units, active, pack units,
    /// weight/volume units), status filter and the conversion factor of
    /// each unit (base units per unit, from UnitConversionService
    /// defaults) so staff see e.g. 1 DOZEN = 12 base units at a glance.
    /// </summary>
    public partial class UnitsListPage : ListPage<Unit, IUnitService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public UnitsListPage(IUnitService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Units";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Units", BrandTheme.Primary),
                ("Active Units", BrandTheme.Accent),
                ("Pack Units", BrandTheme.Warning),
                ("Weight / Volume", BrandTheme.Danger));
            _searchBox.Properties.NullValuePrompt = "🔍 Code / Unit Name / Symbol...";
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
                CommercialListUi.TextColumn("Name", "Unit Name", 240),
                CommercialListUi.TextColumn("Symbol", "Symbol", 110),
                CommercialListUi.TextColumn("Conversion", "Conversion Factor", 260),
                CommercialListUi.TextColumn("DisplayOrder", "Sort Order", 110),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        /// <summary>Base units per unit, mirroring UnitConversionService defaults.</summary>
        private static (decimal? Factor, string Base) ConversionOf(Unit unit)
        {
            switch ((unit.Code ?? string.Empty).Trim().ToUpperInvariant())
            {
                case "PCS": case "PC": case "EA": case "UNIT": return (1m, "pcs");
                case "DOZEN": case "DZ": return (12m, "pcs");
                case "BOX": return (12m, "pcs");
                case "CASE": return (24m, "pcs");
                case "PACK": return (6m, "pcs");
                case "KG": return (1000m, "g");
                case "G": return (1m, "g");
                case "L": case "LITER": return (1000m, "ml");
                case "ML": return (1m, "ml");
                default: return (null, string.Empty);
            }
        }

        private static bool IsPack(Unit unit)
        {
            var (factor, baseUnit) = ConversionOf(unit);
            return factor is > 1 && baseUnit == "pcs";
        }

        private static bool IsWeightVolume(Unit unit)
        {
            var (_, baseUnit) = ConversionOf(unit);
            return baseUnit is "g" or "ml";
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Unit unit) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Conversion":
                    var (factor, baseUnit) = ConversionOf(unit);
                    e.Value = factor == null
                        ? FormLocalizer.Translate("Not configured")
                        : $"1 {unit.Code} = {factor.Value:#,##0} {baseUnit}";
                    e.FormattingApplied = true;
                    if (factor is > 1)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryDark);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "DisplayOrder":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(unit.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, unit.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Unit>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(u => u.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(IsPack));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(IsWeightVolume));
            }

            IEnumerable<Unit> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(u => u.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(u => !u.IsActive);
            return filtered.OrderBy(u => u.DisplayOrder).ThenBy(u => u.Name).ToList();
        }

        protected override IQueryable<Unit> ApplySearchFilter(IQueryable<Unit> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(u =>
                (u.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (u.Name ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (u.Symbol ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<UnitEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Unit();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Unit entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<UnitEditForm>();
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
