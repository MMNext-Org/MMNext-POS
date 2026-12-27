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
    /// Commercial POS sales-returns page: KPI header (returns, refund
    /// total, today's refunds, average refund), period / customer /
    /// status filters, original-invoice link and refund method taken
    /// from the original sale, status badges, and a New Return action.
    /// Refunds stay manager-approved (PosUiGuard) as before.
    /// </summary>
    public partial class SalesReturnsListPage : ListPage<SalesReturn, ISalesReturnService>
    {
        private NativeButton _newReturnButton = null!;
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _customerFilter = null!;
        private NativeComboBoxEdit _returnStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private IReadOnlyDictionary<int, Customer> _customersById = new Dictionary<int, Customer>();
        private IReadOnlyDictionary<int, Sale> _salesById = new Dictionary<int, Sale>();
        private bool _suppressFilterEvents;

        public SalesReturnsListPage(ISalesReturnService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Sales Returns";

        // The New Return toolbar button is the real create action.
        protected override bool ShowNewButton => false;

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Active", "Completed", "Voided" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _newReturnButton = AppendToolbarButton("↩ New Return", async (s, e) => await OnNewAsync(), 190);
            BrandTheme.StylePayButton(_newReturnButton);
            _newReturnButton.Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
            _newReturnButton.ToolTip = "Record a new sales return / refund";

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 190,
                "All", "Today", "This Week", "This Month");
            _customerFilter = CommercialListUi.AddFilterCombo(bar, "Customer", 230);
            _returnStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Completed", "Voided");

            _periodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _customerFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _returnStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _returnStatusFilter.Text == "All" ? string.Empty : _returnStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Returns", BrandTheme.Primary),
                ("Refund Total", BrandTheme.Danger),
                ("Today's Refunds", BrandTheme.Warning),
                ("Average Refund", BrandTheme.Accent));

            _searchBox.Properties.NullValuePrompt = "🔍 Return No / Invoice / Customer / Reason...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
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
                if (_customerFilter.Items.Count > 0) _customerFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("ReturnNo", "Return #", 140),
                CommercialListUi.TextColumn("SaleId", "Original Invoice", 160),
                CommercialListUi.TextColumn("CustomerId", "Customer", 210),
                CommercialListUi.TextColumn("ReturnDate", "Return Date", 160),
                CommercialListUi.MoneyColumn("TotalAmount", "Refund Amount", 150),
                CommercialListUi.TextColumn("RefundMethod", "Refund Method", 150),
                CommercialListUi.TextColumn("Reason", "Reason", 240),
                CommercialListUi.TextColumn("Status", "Status", 130)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not SalesReturn item) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;

            switch (column)
            {
                case "ReturnNo":
                    e.Value = string.IsNullOrWhiteSpace(item.ReturnNo) ? $"#{item.Id}" : item.ReturnNo;
                    e.FormattingApplied = true;
                    break;
                case "SaleId":
                    e.Value = _salesById.TryGetValue(item.SaleId, out var sale)
                        && !string.IsNullOrWhiteSpace(sale.InvoiceNo)
                            ? sale.InvoiceNo
                            : $"#{item.SaleId}";
                    e.FormattingApplied = true;
                    break;
                case "CustomerId":
                    e.Value = _customersById.TryGetValue(item.CustomerId, out var customer)
                        ? customer.Name
                        : FormLocalizer.Translate("Walk-in");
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
                case "RefundMethod":
                    // No refund-method column on the return itself; the
                    // refund goes back through the original tender.
                    e.Value = _salesById.TryGetValue(item.SaleId, out var original)
                        && !string.IsNullOrWhiteSpace(original.PaymentMethod)
                            ? FormLocalizer.Translate(original.PaymentMethod)
                            : "—";
                    e.FormattingApplied = true;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(item.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, item.Status);
                    break;
            }
        }

        protected override async Task<IEnumerable<SalesReturn>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadLookupsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<SalesReturn> filtered = all;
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

            var selectedCustomer = _customerFilter.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedCustomer) && selectedCustomer != "All")
            {
                var customer = _customersById.Values.FirstOrDefault(c => c.Name == selectedCustomer);
                if (customer != null)
                    filtered = filtered.Where(r => r.CustomerId == customer.Id);
            }

            return filtered.OrderByDescending(r => r.ReturnDate).ToList();
        }

        private async Task LoadLookupsAsync(CancellationToken cancellationToken)
        {
            var customerService = _serviceProvider.GetService<ICustomerService>();
            if (customerService != null)
            {
                var customers = await customerService.GetAllAsync(cancellationToken);
                _customersById = customers.ToDictionary(c => c.Id);
                PopulateCustomerFilter(customers);
            }

            var salesService = _serviceProvider.GetService<ISalesService>();
            if (salesService != null)
            {
                var sales = await salesService.GetAllAsync(cancellationToken: cancellationToken);
                _salesById = sales.ToDictionary(s => s.Id);
            }
        }

        private void PopulateCustomerFilter(IReadOnlyList<Customer> customers)
        {
            var current = _customerFilter.Text;
            _suppressFilterEvents = true;
            try
            {
                _customerFilter.Properties.Items.Clear();
                _customerFilter.Properties.Items.Add("All");
                foreach (var customer in customers.OrderBy(c => c.Name))
                    _customerFilter.Properties.Items.Add(customer.Name);
                var index = _customerFilter.Properties.Items.IndexOf(current);
                _customerFilter.SelectedIndex = index >= 0 ? index : 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
        }

        private void UpdateKpis(IReadOnlyList<SalesReturn> all)
        {
            if (_kpiValues.Length < 4) return;
            var active = all.Where(r => r.Status != "Voided").ToList();
            _kpiValues[0].Text = CommercialListUi.Count(active.Count);
            _kpiValues[1].Text = CommercialListUi.Money(active.Sum(r => r.TotalAmount));
            _kpiValues[2].Text = CommercialListUi.Money(active
                .Where(r => r.ReturnDate.ToLocalTime().Date == DateTime.Today)
                .Sum(r => r.TotalAmount));
            _kpiValues[3].Text = CommercialListUi.Money(
                active.Count == 0 ? 0 : active.Average(r => r.TotalAmount));
        }

        protected override IQueryable<SalesReturn> ApplyStatusFilter(IQueryable<SalesReturn> query, string status) =>
            query.Where(r => r.Status == status);

        protected override IQueryable<SalesReturn> ApplyDateFromFilter(IQueryable<SalesReturn> query, DateTime dateFrom) =>
            query.Where(r => r.ReturnDate >= dateFrom);

        protected override IQueryable<SalesReturn> ApplyDateToFilter(IQueryable<SalesReturn> query, DateTime dateTo) =>
            query.Where(r => r.ReturnDate <= dateTo);

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<SalesReturnEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new SalesReturn();
                dialog.SaveEntityData(entity);
                // POS standard: refunds are manager-approved at the till.
                var (allowed, _) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.SaleRefund,
                    $"Refund {entity.TotalAmount:N0} Ks for sale #{entity.SaleId}");
                if (!allowed)
                {
                    ShowInfo("Refund cancelled — manager approval is required.");
                    return;
                }
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(SalesReturn entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<SalesReturnEditForm>();
            dialog.LoadEntityData(entity);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(entity);
                var (allowed, _) = await PosUiGuard.EnsurePermissionAsync(
                    this, _serviceProvider, PosPermissions.SaleRefund,
                    $"Edit refund {entity.ReturnNo} ({entity.TotalAmount:N0} Ks)");
                if (!allowed)
                {
                    ShowInfo("Refund edit cancelled — manager approval is required.");
                    return;
                }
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
