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
    /// Commercial POS purchases page: KPI header (purchases, total value,
    /// outstanding payable, today's purchases), supplier / status
    /// filters, supplier name instead of the raw id, PO/received status
    /// badge, payment-status badge and outstanding payable per purchase.
    /// Payable prefers the open supplier-outstanding rows created for a
    /// purchase (payments recorded on the Outstanding page reduce those)
    /// and falls back to NetAmount - PaidAmount for purchases that have
    /// no outstanding row. Cancelled purchases owe nothing; returned
    /// purchases only owe what an open outstanding row still shows.
    /// </summary>
    public partial class PurchasesListPage : ListPage<Purchase, IPurchaseService>
    {
        private NativeComboBoxEdit _supplierFilter = null!;
        private NativeComboBoxEdit _purchaseStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, Supplier> _suppliersById = new();
        private Dictionary<int, decimal> _openPayableByPurchase = new();
        private HashSet<int> _purchasesWithOutstandingRows = new();
        private bool _suppressFilterEvents;

        public PurchasesListPage(IPurchaseService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Purchases";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[]
            {
                "All", "Active", "Received", "Partially Received", "Hold", "Returned", "Cancelled"
            });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _supplierFilter = CommercialListUi.AddFilterCombo(bar, "Supplier", 240);
            _purchaseStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 220,
                "All", "Active", "Received", "Partially Received", "Hold", "Returned", "Cancelled");

            _supplierFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _purchaseStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = StatusValue(_purchaseStatusFilter.Text);
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Purchases", BrandTheme.Primary),
                ("Total Value", BrandTheme.Accent),
                ("Outstanding Payable", BrandTheme.Danger),
                ("Today's Purchases", BrandTheme.Warning));

            _searchBox.Properties.NullValuePrompt = "🔍 PO / Invoice / Supplier / Notes...";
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
                if (_purchaseStatusFilter.Text != text) _purchaseStatusFilter.Text = text;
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
                if (_supplierFilter.Items.Count > 0) _supplierFilter.SelectedIndex = 0;
                _purchaseStatusFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("InvoiceNo", "PO / Invoice #", 160),
                CommercialListUi.TextColumn("SupplierId", "Supplier", 210),
                CommercialListUi.TextColumn("PurchaseDate", "Purchase Date", 160),
                CommercialListUi.MoneyColumn("TotalAmount", "Total", 130),
                CommercialListUi.MoneyColumn("DiscountAmount", "Discount", 110),
                CommercialListUi.MoneyColumn("TaxAmount", "Tax", 100),
                CommercialListUi.MoneyColumn("NetAmount", "Net Amount", 140),
                CommercialListUi.MoneyColumn("PaidAmount", "Paid", 130),
                CommercialListUi.MoneyColumn("OutstandingPayable", "Outstanding Payable", 170),
                CommercialListUi.TextColumn("PaymentStatus", "Payment Status", 150),
                CommercialListUi.TextColumn("Status", "Status", 170),
                CommercialListUi.TextColumn("Notes", "Notes", 220)
            });
        }

        private decimal PayableFor(Purchase purchase)
        {
            if (purchase.Status == "Cancelled") return 0m;
            if (_purchasesWithOutstandingRows.Contains(purchase.Id))
                return _openPayableByPurchase.TryGetValue(purchase.Id, out var open) ? open : 0m;
            if (purchase.Status == "Returned") return 0m;
            return Math.Max(purchase.NetAmount - purchase.PaidAmount, 0m);
        }

        private static string PaymentStatusFor(Purchase purchase)
        {
            if (purchase.Status is "Cancelled" or "Returned") return "—";
            if (purchase.NetAmount > 0 && purchase.PaidAmount >= purchase.NetAmount) return "Paid";
            return purchase.PaidAmount > 0 ? "Partially Paid" : "Unpaid";
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Purchase purchase) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "InvoiceNo":
                    e.Value = string.IsNullOrWhiteSpace(purchase.InvoiceNo)
                        ? $"#{purchase.Id}"
                        : purchase.InvoiceNo;
                    e.FormattingApplied = true;
                    break;
                case "SupplierId":
                    e.Value = _suppliersById.TryGetValue(purchase.SupplierId, out var supplier)
                        ? supplier.Name
                        : purchase.SupplierId > 0 ? $"#{purchase.SupplierId}" : "—";
                    e.FormattingApplied = true;
                    break;
                case "PurchaseDate":
                    e.Value = purchase.PurchaseDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "NetAmount":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "OutstandingPayable":
                    var payable = PayableFor(purchase);
                    e.Value = payable.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (payable > 0 && e.CellStyle != null)
                    {
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "PaymentStatus":
                    var paymentStatus = PaymentStatusFor(purchase);
                    e.Value = paymentStatus == "—"
                        ? "—"
                        : FormLocalizer.Translate(paymentStatus);
                    e.FormattingApplied = true;
                    switch (paymentStatus)
                    {
                        case "Paid":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Partially Paid":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        case "Unpaid":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                            break;
                    }
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(StatusLabel(purchase.Status));
                    e.FormattingApplied = true;
                    switch (purchase.Status)
                    {
                        case "Received":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Active":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                            break;
                        case "PartiallyReceived":
                        case "Hold":
                        case "Returned":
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

        protected override async Task<IEnumerable<Purchase>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<Purchase> filtered = all;
            var selectedSupplier = _supplierFilter.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedSupplier) && selectedSupplier != "All")
            {
                var supplier = _suppliersById.Values.FirstOrDefault(s => s.Name == selectedSupplier);
                if (supplier != null)
                    filtered = filtered.Where(p => p.SupplierId == supplier.Id);
            }

            return filtered.OrderByDescending(p => p.PurchaseDate).ToList();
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

            _openPayableByPurchase = new Dictionary<int, decimal>();
            _purchasesWithOutstandingRows = new HashSet<int>();
            var outstandingService = _serviceProvider.GetService<IOutstandingService>();
            if (outstandingService != null)
            {
                var rows = await outstandingService.GetAllSupplierOutstandingAsync(cancellationToken);
                foreach (var row in rows.Where(r => r.PurchaseId is > 0))
                {
                    _purchasesWithOutstandingRows.Add(row.PurchaseId!.Value);
                    if (row.Status == "Open" && row.Balance > 0)
                    {
                        _openPayableByPurchase[row.PurchaseId.Value] =
                            _openPayableByPurchase.TryGetValue(row.PurchaseId.Value, out var sum)
                                ? sum + row.Balance
                                : row.Balance;
                    }
                }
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

        private void UpdateKpis(IReadOnlyList<Purchase> all)
        {
            if (_kpiValues.Length < 4) return;
            var live = all.Where(p => p.Status != "Cancelled").ToList();
            _kpiValues[0].Text = CommercialListUi.Count(live.Count);
            _kpiValues[1].Text = CommercialListUi.Money(live.Sum(p => p.NetAmount));
            _kpiValues[2].Text = CommercialListUi.Money(live.Sum(PayableFor));
            _kpiValues[3].Text = CommercialListUi.Money(live
                .Where(p => p.PurchaseDate.ToLocalTime().Date == DateTime.Today)
                .Sum(p => p.NetAmount));
        }

        protected override IQueryable<Purchase> ApplySearchFilter(IQueryable<Purchase> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var keyword = searchText.Trim();
            return query.AsEnumerable().Where(p =>
                p.Id.ToString().Contains(keyword)
                || p.InvoiceNo.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || (p.Notes?.Contains(keyword, StringComparison.OrdinalIgnoreCase) ?? false)
                || (_suppliersById.TryGetValue(p.SupplierId, out var supplier)
                    && supplier.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)))
                .AsQueryable();
        }

        protected override IQueryable<Purchase> ApplyStatusFilter(IQueryable<Purchase> query, string status) =>
            query.Where(p => p.Status == StatusValue(status));

        protected override IQueryable<Purchase> ApplyDateFromFilter(IQueryable<Purchase> query, DateTime dateFrom) =>
            query.Where(p => p.PurchaseDate >= dateFrom);

        protected override IQueryable<Purchase> ApplyDateToFilter(IQueryable<Purchase> query, DateTime dateTo) =>
            query.Where(p => p.PurchaseDate <= dateTo);

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Purchase();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Purchase entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PurchaseEditForm>();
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
