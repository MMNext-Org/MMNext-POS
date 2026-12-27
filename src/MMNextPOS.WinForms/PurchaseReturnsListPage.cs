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
    /// Commercial POS purchase-returns page: KPI header (returns, return
    /// value, today's returns, average return), period / supplier /
    /// status filters, original purchase and supplier names instead of
    /// raw ids, and status + supplier-credit badges. There is no
    /// refund-method / credit-note field on <see cref="PurchaseReturn"/>,
    /// so the credit badge is derived from the return status only
    /// (received by the supplier = credit due, still open = pending
    /// credit); no cash-refund amount is recorded anywhere to show.
    /// </summary>
    public partial class PurchaseReturnsListPage : ListPage<PurchaseReturn, IPurchaseReturnRepository>
    {
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _supplierFilter = null!;
        private NativeComboBoxEdit _returnStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, Supplier> _suppliersById = new();
        private Dictionary<int, Purchase> _purchasesById = new();
        private bool _suppressFilterEvents;

        public PurchaseReturnsListPage(IPurchaseReturnRepository service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Purchase Returns";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[]
            {
                "All", "Active", "Received", "Partially Received", "Cancelled"
            });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 190,
                "All", "Today", "This Week", "This Month");
            _supplierFilter = CommercialListUi.AddFilterCombo(bar, "Supplier", 240);
            _returnStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 220,
                "All", "Active", "Received", "Partially Received", "Cancelled");

            _periodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _supplierFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _returnStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = StatusValue(_returnStatusFilter.Text);
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Returns", BrandTheme.Primary),
                ("Total Return Value", BrandTheme.Danger),
                ("Today's Returns", BrandTheme.Warning),
                ("Average Return", BrandTheme.Accent));

            _searchBox.Properties.NullValuePrompt = "🔍 Return # / Original Purchase / Supplier / Reason...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private static string StatusLabel(string? status) => status switch
        {
            "PartiallyReceived" => "Partially Received",
            _ => status ?? string.Empty
        };

        private static string StatusValue(string label) => label switch
        {
            "All" => string.Empty,
            "Partially Received" => "PartiallyReceived",
            _ => label
        };

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : StatusLabel(status);
                if (_returnStatusFilter.Text != text) _returnStatusFilter.Text = text;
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
                _periodFilter.SelectedIndex = 0;
                if (_supplierFilter.Items.Count > 0) _supplierFilter.SelectedIndex = 0;
                _returnStatusFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("ReturnNo", "Return #", 150),
                CommercialListUi.TextColumn("PurchaseId", "Original Purchase", 180),
                CommercialListUi.TextColumn("SupplierId", "Supplier", 210),
                CommercialListUi.TextColumn("ReturnDate", "Return Date", 160),
                CommercialListUi.MoneyColumn("TotalAmount", "Return Amount", 150),
                CommercialListUi.TextColumn("Settlement", "Supplier Credit", 170),
                CommercialListUi.TextColumn("Reason", "Reason", 240),
                CommercialListUi.TextColumn("Status", "Status", 170)
            });
        }

        private static string CreditLabel(PurchaseReturn item) => item.Status switch
        {
            "Received" => "Credit Due",
            "Cancelled" => "—",
            _ => "Pending Credit"
        };

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not PurchaseReturn item) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "ReturnNo":
                    e.Value = string.IsNullOrWhiteSpace(item.ReturnNo) ? $"#{item.Id}" : item.ReturnNo;
                    e.FormattingApplied = true;
                    break;
                case "PurchaseId":
                    e.Value = _purchasesById.TryGetValue(item.PurchaseId, out var purchase)
                        && !string.IsNullOrWhiteSpace(purchase.InvoiceNo)
                            ? purchase.InvoiceNo
                            : item.PurchaseId > 0 ? $"#{item.PurchaseId}" : "—";
                    e.FormattingApplied = true;
                    break;
                case "SupplierId":
                    e.Value = _suppliersById.TryGetValue(item.SupplierId, out var supplier)
                        ? supplier.Name
                        : item.SupplierId > 0 ? $"#{item.SupplierId}" : "—";
                    e.FormattingApplied = true;
                    break;
                case "ReturnDate":
                    e.Value = item.ReturnDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "TotalAmount":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                    }
                    break;
                case "Settlement":
                    var credit = CreditLabel(item);
                    e.Value = credit == "—" ? "—" : FormLocalizer.Translate(credit);
                    e.FormattingApplied = true;
                    switch (credit)
                    {
                        case "Credit Due":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Pending Credit":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                            break;
                    }
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(StatusLabel(item.Status));
                    e.FormattingApplied = true;
                    switch (item.Status)
                    {
                        case "Received":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Active":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                            break;
                        case "PartiallyReceived":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        case "Cancelled":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                            break;
                    }
                    break;
            }
        }

        protected override async Task<IEnumerable<PurchaseReturn>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<PurchaseReturn> filtered = all;
            var today = DateTime.Today;
            filtered = _periodFilter.Text switch
            {
                "Today" => filtered.Where(r => r.ReturnDate.ToLocalTime().Date == today),
                "This Week" => filtered.Where(r => r.ReturnDate.ToLocalTime().Date >= today.AddDays(-6)),
                "This Month" => filtered.Where(r =>
                    r.ReturnDate.ToLocalTime().Year == today.Year
                    && r.ReturnDate.ToLocalTime().Month == today.Month),
                _ => filtered
            };

            var selectedSupplier = _supplierFilter.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedSupplier) && selectedSupplier != "All")
            {
                var supplier = _suppliersById.Values.FirstOrDefault(s => s.Name == selectedSupplier);
                if (supplier != null)
                    filtered = filtered.Where(r => r.SupplierId == supplier.Id);
            }

            return filtered.OrderByDescending(r => r.ReturnDate).ToList();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            var supplierService = _serviceProvider.GetService<ISupplierService>();
            if (supplierService != null)
            {
                var suppliers = await supplierService.GetAllAsync(cancellationToken);
                _suppliersById = suppliers.ToDictionary(s => s.Id);
                PopulateSupplierFilter(suppliers);
            }

            var purchaseService = _serviceProvider.GetService<IPurchaseService>();
            if (purchaseService != null)
            {
                var purchases = await purchaseService.GetAllAsync(cancellationToken);
                _purchasesById = purchases.ToDictionary(p => p.Id);
            }
        }

        private void PopulateSupplierFilter(IReadOnlyList<Supplier> suppliers)
        {
            var current = _supplierFilter.Text;
            _suppressFilterEvents = true;
            try
            {
                _supplierFilter.Properties.Items.Clear();
                _supplierFilter.Properties.Items.Add("All");
                foreach (var supplier in suppliers.OrderBy(s => s.Name))
                    _supplierFilter.Properties.Items.Add(supplier.Name);
                var index = _supplierFilter.Properties.Items.IndexOf(current);
                _supplierFilter.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<PurchaseReturn> all)
        {
            if (_kpiValues.Length < 4) return;
            var live = all.Where(r => r.Status != "Cancelled").ToList();
            _kpiValues[0].Text = CommercialListUi.Count(live.Count);
            _kpiValues[1].Text = CommercialListUi.Money(live.Sum(r => r.TotalAmount));
            _kpiValues[2].Text = CommercialListUi.Money(live
                .Where(r => r.ReturnDate.ToLocalTime().Date == DateTime.Today)
                .Sum(r => r.TotalAmount));
            _kpiValues[3].Text = CommercialListUi.Money(
                live.Count == 0 ? 0 : live.Average(r => r.TotalAmount));
        }

        protected override IQueryable<PurchaseReturn> ApplySearchFilter(
            IQueryable<PurchaseReturn> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var keyword = searchText.Trim();
            return query.AsEnumerable().Where(r =>
                r.Id.ToString().Contains(keyword)
                || r.ReturnNo.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || (r.Reason?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)
                || (_suppliersById.TryGetValue(r.SupplierId, out var supplier)
                    && supplier.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                || (_purchasesById.TryGetValue(r.PurchaseId, out var purchase)
                    && purchase.InvoiceNo.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
                .AsQueryable();
        }

        protected override IQueryable<PurchaseReturn> ApplyStatusFilter(
            IQueryable<PurchaseReturn> query, string status) =>
            query.Where(r => r.Status == StatusValue(status));

        protected override IQueryable<PurchaseReturn> ApplyDateFromFilter(
            IQueryable<PurchaseReturn> query, DateTime dateFrom) =>
            query.Where(r => r.ReturnDate >= dateFrom);

        protected override IQueryable<PurchaseReturn> ApplyDateToFilter(
            IQueryable<PurchaseReturn> query, DateTime dateTo) =>
            query.Where(r => r.ReturnDate <= dateTo);

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new PurchaseReturn();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(PurchaseReturn entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseReturnEditForm>();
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
