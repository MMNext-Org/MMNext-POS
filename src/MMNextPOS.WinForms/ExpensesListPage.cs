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
    /// Commercial POS expenses page: KPI header (today, this month,
    /// total, average expense), category / period / status filters,
    /// category and vendor names resolved from their services, payment
    /// method and status badge per expense. KPIs cover every recorded
    /// expense (Active and Closed both count as money spent), matching
    /// the other commercial list pages whose KPIs ignore the filters.
    /// </summary>
    public partial class ExpensesListPage : ListPage<Expense, IExpenseService>
    {
        private NativeComboBoxEdit _categoryFilter = null!;
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _expenseStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private IReadOnlyDictionary<int, ExpenseType> _typesById = new Dictionary<int, ExpenseType>();
        private IReadOnlyDictionary<int, Supplier> _vendorsById = new Dictionary<int, Supplier>();
        private bool _suppressFilterEvents;

        public ExpensesListPage(IExpenseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Expenses";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            // Expense statuses are Active / Closed (see ExpenseEditForm);
            // narrow the advanced-filter status list to match and keep it
            // in sync with the filter-bar combo below.
            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Active", "Closed" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _categoryFilter = CommercialListUi.AddFilterCombo(bar, "Category", 230);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 190,
                "All", "Today", "This Week", "This Month");
            _expenseStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Closed");

            _categoryFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _periodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _expenseStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _expenseStatusFilter.Text == "All" ? string.Empty : _expenseStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Today's Expenses", BrandTheme.Warning),
                ("This Month", BrandTheme.Accent),
                ("Total Expenses", BrandTheme.Danger),
                ("Average Expense", BrandTheme.Primary));

            _searchBox.Properties.NullValuePrompt = "🔍 Expense No / Description / Reference...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_expenseStatusFilter.Text != text) _expenseStatusFilter.Text = text;
                if (_statusFilter.Text != text) _statusFilter.Text = text;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                if (_categoryFilter.Items.Count > 0) _categoryFilter.SelectedIndex = 0;
                _periodFilter.SelectedIndex = 0;
                _expenseStatusFilter.SelectedIndex = 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("ExpenseNo", "Expense #", 140),
                CommercialListUi.TextColumn("ExpenseDate", "Date", 120),
                CommercialListUi.TextColumn("ExpenseTypeId", "Category", 190),
                CommercialListUi.TextColumn("Description", "Description", 270),
                CommercialListUi.MoneyColumn("Amount", "Amount", 150),
                CommercialListUi.TextColumn("PaymentMethod", "Payment Method", 150),
                CommercialListUi.TextColumn("VendorId", "Vendor", 180),
                CommercialListUi.TextColumn("ReferenceNo", "Reference", 140),
                CommercialListUi.TextColumn("Status", "Status", 120)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Expense expense) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "ExpenseNo":
                    e.Value = string.IsNullOrWhiteSpace(expense.ExpenseNo) ? $"#{expense.Id}" : expense.ExpenseNo;
                    e.FormattingApplied = true;
                    break;
                case "ExpenseDate":
                    // Expense dates are entered as local calendar dates
                    // (ExpenseEditForm defaults to DateTime.Today), so no
                    // UTC conversion here.
                    e.Value = expense.ExpenseDate.ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "ExpenseTypeId":
                    e.Value = _typesById.TryGetValue(expense.ExpenseTypeId, out var type)
                        ? type.Name
                        : FormLocalizer.Translate("Uncategorized");
                    e.FormattingApplied = true;
                    break;
                case "Description":
                    e.Value = string.IsNullOrWhiteSpace(expense.Description) ? "—" : expense.Description;
                    e.FormattingApplied = true;
                    break;
                case "Amount":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                    }
                    break;
                case "PaymentMethod":
                    e.Value = string.IsNullOrWhiteSpace(expense.PaymentMethod)
                        ? "—"
                        : FormLocalizer.Translate(expense.PaymentMethod);
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "VendorId":
                    e.Value = expense.VendorId.HasValue
                        && _vendorsById.TryGetValue(expense.VendorId.Value, out var vendor)
                            ? vendor.Name
                            : "—";
                    e.FormattingApplied = true;
                    break;
                case "ReferenceNo":
                    e.Value = string.IsNullOrWhiteSpace(expense.ReferenceNo) ? "—" : expense.ReferenceNo;
                    e.FormattingApplied = true;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(expense.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, expense.Status);
                    break;
            }
        }

        protected override async Task<IEnumerable<Expense>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<Expense> filtered = all;

            var selectedCategory = _categoryFilter.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedCategory) && selectedCategory != "All")
            {
                var type = _typesById.Values.FirstOrDefault(t => t.Name == selectedCategory);
                if (type != null)
                    filtered = filtered.Where(e => e.ExpenseTypeId == type.Id);
            }

            var today = DateTime.Today;
            filtered = _periodFilter.Text switch
            {
                "Today" => filtered.Where(e => e.ExpenseDate.Date == today),
                "This Week" => filtered.Where(e => e.ExpenseDate.Date >= today.AddDays(-6)),
                "This Month" => filtered.Where(e =>
                    e.ExpenseDate.Year == today.Year && e.ExpenseDate.Month == today.Month),
                _ => filtered
            };

            return filtered
                .OrderByDescending(e => e.ExpenseDate)
                .ThenByDescending(e => e.Id)
                .ToList();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            try
            {
                var typeService = _serviceProvider.GetService<IExpenseTypeService>();
                if (typeService != null)
                {
                    var types = await typeService.GetAllAsync(cancellationToken);
                    _typesById = types.ToDictionary(t => t.Id);
                    PopulateCategoryFilter(types);
                }
            }
            catch
            {
                // Category names are display-only; never block the list.
            }

            try
            {
                var supplierService = _serviceProvider.GetService<ISupplierService>();
                if (supplierService != null)
                {
                    var vendors = await supplierService.GetAllAsync(cancellationToken);
                    _vendorsById = vendors.ToDictionary(v => v.Id);
                }
            }
            catch
            {
                // Vendor names are display-only; never block the list.
            }
        }

        private void PopulateCategoryFilter(IReadOnlyList<ExpenseType> types)
        {
            var current = _categoryFilter.Text;
            _suppressFilterEvents = true;
            try
            {
                _categoryFilter.Properties.Items.Clear();
                _categoryFilter.Properties.Items.Add("All");
                foreach (var type in types.OrderBy(t => t.DisplayOrder).ThenBy(t => t.Name))
                    _categoryFilter.Properties.Items.Add(type.Name);
                var index = _categoryFilter.Properties.Items.IndexOf(current);
                _categoryFilter.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<Expense> all)
        {
            if (_kpiValues.Length < 4) return;
            var today = DateTime.Today;
            _kpiValues[0].Text = CommercialListUi.Money(all
                .Where(e => e.ExpenseDate.Date == today)
                .Sum(e => e.Amount));
            _kpiValues[1].Text = CommercialListUi.Money(all
                .Where(e => e.ExpenseDate.Year == today.Year && e.ExpenseDate.Month == today.Month)
                .Sum(e => e.Amount));
            _kpiValues[2].Text = CommercialListUi.Money(all.Sum(e => e.Amount));
            _kpiValues[3].Text = CommercialListUi.Money(
                all.Count == 0 ? 0 : all.Average(e => e.Amount));
        }

        protected override IQueryable<Expense> ApplyStatusFilter(IQueryable<Expense> query, string status) =>
            query.Where(e => e.Status == status);

        protected override IQueryable<Expense> ApplyDateFromFilter(IQueryable<Expense> query, DateTime dateFrom) =>
            query.Where(e => e.ExpenseDate >= dateFrom.Date);

        protected override IQueryable<Expense> ApplyDateToFilter(IQueryable<Expense> query, DateTime dateTo) =>
            query.Where(e => e.ExpenseDate < dateTo.Date.AddDays(1));

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Expense();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Expense entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<ExpenseEditForm>();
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
