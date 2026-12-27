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
    /// Commercial POS expense-types page: KPI header (types, active
    /// types, expenses recorded, total spent), status filter, live
    /// expense count / total / share of spend per type taken from the
    /// recorded expenses, sort order and active/inactive badge.
    /// </summary>
    public partial class ExpenseTypesListPage : ListPage<ExpenseType, IExpenseTypeService>
    {
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, (int Count, decimal Total)> _expenseStats = new();
        private decimal _totalSpent;
        private bool _suppressFilterEvents;

        public ExpenseTypesListPage(IExpenseTypeService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Expense Types";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Expense Types", BrandTheme.Primary),
                ("Active Types", BrandTheme.Accent),
                ("Expenses Recorded", BrandTheme.Warning),
                ("Total Expenses", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Code / Expense Type Name...";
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
                CommercialListUi.TextColumn("Name", "Name", 240),
                CommercialListUi.TextColumn("Description", "Description", 300),
                CommercialListUi.TextColumn("ExpenseCount", "Expenses", 110),
                CommercialListUi.MoneyColumn("ExpenseTotal", "Total Expenses", 160),
                CommercialListUi.TextColumn("Share", "Share %", 110),
                CommercialListUi.TextColumn("DisplayOrder", "Sort Order", 110),
                CommercialListUi.TextColumn("IsActive", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not ExpenseType type) return;
            _expenseStats.TryGetValue(type.Id, out var stats);

            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Description":
                    e.Value = string.IsNullOrWhiteSpace(type.Description) ? "—" : type.Description;
                    e.FormattingApplied = true;
                    break;
                case "ExpenseCount":
                    e.Value = stats.Count.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "ExpenseTotal":
                    e.Value = stats.Total.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (stats.Total > 0 && e.CellStyle != null)
                    {
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                    }
                    break;
                case "Share":
                    e.Value = _totalSpent > 0
                        ? (stats.Total / _totalSpent * 100m).ToString("0.0") + "%"
                        : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "DisplayOrder":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(type.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, type.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<ExpenseType>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();

            var recorded = 0;
            try
            {
                var expenseService = _serviceProvider.GetService<IExpenseService>();
                if (expenseService != null)
                {
                    var expenses = await expenseService.GetAllAsync(cancellationToken);
                    recorded = expenses.Count;
                    _totalSpent = expenses.Sum(e => e.Amount);
                    _expenseStats = expenses
                        .GroupBy(e => e.ExpenseTypeId)
                        .ToDictionary(g => g.Key, g => (g.Count(), g.Sum(e => e.Amount)));
                }
            }
            catch
            {
                // Per-type totals are display-only; never block the list.
                _expenseStats = new Dictionary<int, (int Count, decimal Total)>();
                _totalSpent = 0;
            }

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(t => t.IsActive));
                _kpiValues[2].Text = CommercialListUi.Count(recorded);
                _kpiValues[3].Text = CommercialListUi.Money(_totalSpent);
            }

            IEnumerable<ExpenseType> filtered = all;
            if (_statusCombo.Text == "Active") filtered = filtered.Where(t => t.IsActive);
            else if (_statusCombo.Text == "Inactive") filtered = filtered.Where(t => !t.IsActive);
            return filtered.OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name).ToList();
        }

        protected override IQueryable<ExpenseType> ApplySearchFilter(IQueryable<ExpenseType> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(t =>
                (t.Code ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (t.Name ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                (t.Description ?? string.Empty).ToLowerInvariant().Contains(kw));
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseTypeEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new ExpenseType();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(ExpenseType entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseTypeEditForm>();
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
