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
    /// Commercial POS payments page: KPI header (money in from
    /// customers, money out to suppliers, net, pending count), period /
    /// direction / method / status filters, a Money In / Money Out
    /// direction badge with signed amounts, the customer / supplier
    /// name instead of a raw id, and status badges. Totals follow the
    /// payment-breakdown rule: Cancelled and Bounced rows are excluded,
    /// everything else (including Pending) counts. CRUD behaviour is
    /// unchanged.
    /// </summary>
    public partial class PaymentsListPage : ListPage<Payment, IPaymentService>
    {
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _directionFilter = null!;
        private NativeComboBoxEdit _methodFilter = null!;
        private NativeComboBoxEdit _paymentStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private IReadOnlyDictionary<int, string> _customerNames = new Dictionary<int, string>();
        private IReadOnlyDictionary<int, string> _supplierNames = new Dictionary<int, string>();
        private bool _suppressFilterEvents;

        public PaymentsListPage(IPaymentService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Payments";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            // Restrict the advanced status filter to payment statuses
            // (Completed = posted by a sale / purchase) and keep it in
            // sync with the visible status combo.
            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(
                new[] { "All", "Completed", "Cleared", "Pending", "Bounced", "Cancelled" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 140,
                "All", "Today", "This Week", "This Month");
            _directionFilter = CommercialListUi.AddFilterCombo(bar, "Direction", 140,
                "All", "Money In", "Money Out");
            // Method items are filled from the methods actually present
            // in the loaded payments (Cash, KBZPay, Cheque, ...).
            _methodFilter = CommercialListUi.AddFilterCombo(bar, "Method", 150, "All");
            _paymentStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 140,
                "All", "Completed", "Cleared", "Pending", "Bounced", "Cancelled");

            _periodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _directionFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _methodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _paymentStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _paymentStatusFilter.Text == "All" ? string.Empty : _paymentStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Money In", BrandTheme.Primary),
                ("Money Out", BrandTheme.Danger),
                ("Net", BrandTheme.Accent),
                ("Pending Payments", BrandTheme.Warning));

            _searchBox.Properties.NullValuePrompt = "🔍 Payment # / Method / Reference...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_paymentStatusFilter.Text != text) _paymentStatusFilter.Text = text;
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
                _directionFilter.SelectedIndex = 0;
                if (_methodFilter.Items.Count > 0) _methodFilter.SelectedIndex = 0;
                _paymentStatusFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("PaymentNo", "Payment #", 160),
                CommercialListUi.TextColumn("PaymentDate", "Date", 160),
                CommercialListUi.TextColumn("Direction", "Direction", 130),
                CommercialListUi.TextColumn("PaymentType", "Type", 110),
                CommercialListUi.TextColumn("Party", "Customer / Supplier", 220),
                CommercialListUi.TextColumn("Method", "Method", 140),
                CommercialListUi.MoneyColumn("Amount", "Amount", 150),
                CommercialListUi.TextColumn("ReferenceNo", "Reference", 150),
                CommercialListUi.TextColumn("Status", "Status", 130)
            });
        }

        private static bool IsMoneyIn(Payment payment) =>
            string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase);

        private static bool IsMoneyOut(Payment payment) =>
            string.Equals(payment.PaymentType, "Supplier", StringComparison.OrdinalIgnoreCase);

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Payment payment) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "PaymentNo":
                    e.Value = string.IsNullOrWhiteSpace(payment.PaymentNo) ? $"#{payment.Id}" : payment.PaymentNo;
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "PaymentDate":
                    e.Value = payment.PaymentDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "Direction":
                    if (IsMoneyIn(payment))
                    {
                        e.Value = "▼ " + FormLocalizer.Translate("Money In");
                        e.FormattingApplied = true;
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                    }
                    else if (IsMoneyOut(payment))
                    {
                        e.Value = "▲ " + FormLocalizer.Translate("Money Out");
                        e.FormattingApplied = true;
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    }
                    else
                    {
                        e.Value = "—";
                        e.FormattingApplied = true;
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                    }
                    break;
                case "PaymentType":
                    e.Value = FormLocalizer.Translate(payment.PaymentType ?? string.Empty);
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Party":
                    e.Value = PartyName(payment);
                    e.FormattingApplied = true;
                    break;
                case "Method":
                    e.Value = string.IsNullOrWhiteSpace(payment.Method)
                        ? "—"
                        : FormLocalizer.Translate(payment.Method.Trim());
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Amount":
                    e.Value = (IsMoneyOut(payment) ? "-" : "+") + payment.Amount.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        e.CellStyle.ForeColor = IsMoneyOut(payment)
                            ? BrandTheme.Danger
                            : BrandTheme.PrimaryDark;
                    }
                    break;
                case "ReferenceNo":
                    if (string.IsNullOrWhiteSpace(e.Value as string))
                    {
                        e.Value = "—";
                        e.FormattingApplied = true;
                    }
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(payment.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    switch (payment.Status)
                    {
                        case "Cleared":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Pending":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                        case "Bounced":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.StatusBadge(e.CellStyle, payment.Status);
                            break;
                    }
                    break;
            }
        }

        private string PartyName(Payment payment)
        {
            if (payment.CustomerId is > 0
                && _customerNames.TryGetValue(payment.CustomerId.Value, out var customer))
                return customer;
            if (payment.SupplierId is > 0
                && _supplierNames.TryGetValue(payment.SupplierId.Value, out var supplier))
                return supplier;
            if (payment.SaleId is > 0)
                return $"{FormLocalizer.Translate("Sale")} #{payment.SaleId.Value}";
            if (payment.PurchaseId is > 0)
                return $"{FormLocalizer.Translate("Purchase")} #{payment.PurchaseId.Value}";
            if (payment.CustomerId is > 0)
                return $"{FormLocalizer.Translate("Customer")} #{payment.CustomerId.Value}";
            if (payment.SupplierId is > 0)
                return $"{FormLocalizer.Translate("Supplier")} #{payment.SupplierId.Value}";
            return "—";
        }

        protected override async Task<IEnumerable<Payment>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadPartyNamesAsync(cancellationToken);
            PopulateMethodFilter(all);
            UpdateKpis(all);

            IEnumerable<Payment> filtered = all;
            var today = DateTime.Today;
            filtered = _periodFilter.Text switch
            {
                "Today" => filtered.Where(p => p.PaymentDate.ToLocalTime().Date == today),
                "This Week" => filtered.Where(p => p.PaymentDate.ToLocalTime().Date >= today.AddDays(-6)),
                "This Month" => filtered.Where(p =>
                    p.PaymentDate.ToLocalTime().Year == today.Year
                    && p.PaymentDate.ToLocalTime().Month == today.Month),
                _ => filtered
            };

            filtered = _directionFilter.Text switch
            {
                "Money In" => filtered.Where(IsMoneyIn),
                "Money Out" => filtered.Where(IsMoneyOut),
                _ => filtered
            };

            var method = _methodFilter.Text;
            if (!string.IsNullOrEmpty(method) && method != "All")
            {
                filtered = filtered.Where(p => string.Equals(
                    p.Method?.Trim(), method, StringComparison.OrdinalIgnoreCase));
            }

            return filtered
                .OrderByDescending(p => p.PaymentDate)
                .ThenByDescending(p => p.Id)
                .ToList();
        }

        private async Task LoadPartyNamesAsync(CancellationToken cancellationToken)
        {
            var customerService = _serviceProvider.GetService<ICustomerService>();
            if (customerService != null)
            {
                var customers = await customerService.GetAllAsync(cancellationToken);
                _customerNames = customers.ToDictionary(c => c.Id, c => c.Name);
            }

            var supplierService = _serviceProvider.GetService<ISupplierService>();
            if (supplierService != null)
            {
                var suppliers = await supplierService.GetAllAsync(cancellationToken);
                _supplierNames = suppliers.ToDictionary(s => s.Id, s => s.Name);
            }
        }

        private void PopulateMethodFilter(IReadOnlyList<Payment> all)
        {
            var current = _methodFilter.Text;
            _suppressFilterEvents = true;
            try
            {
                _methodFilter.Properties.Items.Clear();
                _methodFilter.Properties.Items.Add("All");
                foreach (var method in all
                    .Select(p => p.Method?.Trim())
                    .Where(m => !string.IsNullOrEmpty(m))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(m => m, StringComparer.OrdinalIgnoreCase))
                {
                    _methodFilter.Properties.Items.Add(method!);
                }
                var index = _methodFilter.Properties.Items.IndexOf(current);
                _methodFilter.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<Payment> all)
        {
            if (_kpiValues.Length < 4) return;
            var counted = all.Where(p =>
                !string.Equals(p.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(p.Status, "Bounced", StringComparison.OrdinalIgnoreCase)).ToList();
            var moneyIn = counted.Where(IsMoneyIn).Sum(p => p.Amount);
            var moneyOut = counted.Where(IsMoneyOut).Sum(p => p.Amount);
            _kpiValues[0].Text = CommercialListUi.Money(moneyIn);
            _kpiValues[1].Text = CommercialListUi.Money(moneyOut);
            _kpiValues[2].Text = CommercialListUi.Money(moneyIn - moneyOut);
            _kpiValues[3].Text = CommercialListUi.Count(
                all.Count(p => string.Equals(p.Status, "Pending", StringComparison.OrdinalIgnoreCase)));
        }

        protected override IQueryable<Payment> ApplyStatusFilter(IQueryable<Payment> query, string status) =>
            query.Where(p => p.Status == status);

        protected override IQueryable<Payment> ApplyDateFromFilter(IQueryable<Payment> query, DateTime dateFrom) =>
            query.Where(p => p.PaymentDate >= dateFrom);

        protected override IQueryable<Payment> ApplyDateToFilter(IQueryable<Payment> query, DateTime dateTo) =>
            query.Where(p => p.PaymentDate <= dateTo);

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<PaymentEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Payment();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Payment entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<PaymentEditForm>();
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
