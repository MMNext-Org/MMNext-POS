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
    /// Commercial POS taxes page: KPI header (taxes, active taxes,
    /// average active rate, tax collected on completed sales), status
    /// filter, rate column and active/inactive badge. Sales store only
    /// a combined TaxAmount with no link back to a tax row, so the
    /// collected figure is a single total across all taxes; a
    /// per-tax collected column cannot be derived from existing data.
    /// </summary>
    public partial class TaxesListPage : ListPage<Tax, ITaxService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public TaxesListPage(ITaxService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Taxes";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Taxes", BrandTheme.Primary),
                ("Active Taxes", BrandTheme.Accent),
                ("Average Rate", BrandTheme.Warning),
                ("Tax Collected", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Code / Tax Name...";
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
                CommercialListUi.TextColumn("Code", "Code", 140),
                CommercialListUi.TextColumn("Name", "Name", 300),
                CommercialListUi.TextColumn("Rate", "Rate", 150),
                CommercialListUi.TextColumn("DisplayOrder", "Sort Order", 120),
                CommercialListUi.TextColumn("IsActive", "Status", 130)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Tax tax) return;

            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Rate":
                    // Rate is stored as a fraction (0.05 = 5%).
                    e.Value = (tax.Rate * 100m).ToString("0.##") + "%";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
                        e.CellStyle.ForeColor = tax.IsActive ? BrandTheme.PrimaryDark : BrandTheme.MutedText;
                    }
                    break;
                case "DisplayOrder":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(tax.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, tax.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Tax>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
            var active = all.Where(t => t.IsActive).ToList();

            decimal? taxCollected = null;
            try
            {
                var salesService = _serviceProvider.GetService<ISalesService>();
                if (salesService != null)
                {
                    var sales = await salesService.GetAllAsync(cancellationToken: cancellationToken);
                    taxCollected = sales
                        .Where(s => s.Status == "Completed")
                        .Sum(s => s.TaxAmount);
                }
            }
            catch
            {
                // The collected total is display-only; never block the list.
            }

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(active.Count);
                _kpiValues[2].Text = active.Count == 0
                    ? "—"
                    : (active.Average(t => t.Rate) * 100m).ToString("0.##") + "%";
                _kpiValues[3].Text = taxCollected.HasValue
                    ? CommercialListUi.Money(taxCollected.Value)
                    : "—";
            }

            IEnumerable<Tax> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(t => t.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(t => !t.IsActive);
            return filtered.OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name).ToList();
        }

        protected override IQueryable<Tax> ApplySearchFilter(IQueryable<Tax> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(t =>
                (t.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (t.Name ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<TaxEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Tax();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Tax entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<TaxEditForm>();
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
