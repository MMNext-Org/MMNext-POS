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
    /// Commercial POS customers page: KPI header (customers, VIPs,
    /// loyalty points, outstanding balance), segment / active filters,
    /// loyalty points, credit limit, outstanding balance, purchase
    /// count / total spend and VIP segment badge per customer, plus a
    /// purchase-history dialog. Segmentation uses the existing RFM
    /// <see cref="ICustomerSegmentationService"/>; numbers come from
    /// completed sales and open outstanding rows only.
    /// </summary>
    public partial class CustomersListPage : ListPage<Customer, ICustomerService>
    {
        private readonly ISalesService _salesService;

        private NativeButton _historyButton = null!;
        private NativeComboBoxEdit _segmentFilter = null!;
        private NativeComboBoxEdit _activeFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, CustomerSegmentResult> _segments = new();
        private Dictionary<int, decimal> _outstandingByCustomer = new();
        private Dictionary<int, List<Sale>> _salesByCustomer = new();
        private bool _suppressFilterEvents;

        public CustomersListPage(ICustomerService service, ISalesService salesService, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        /// <summary>
        /// Adds the "Import CSV" toolbar button (Admin/Manager only - controlled by MainForm).
        /// Opens the bulk customer import dialog and reloads the grid on success.
        /// </summary>
        public void AddImportButton()
        {
            AppendToolbarButton("Import CSV", async (s, e) => await OpenImportDialogAsync());
        }

        private async Task OpenImportDialogAsync()
        {
            using var dialog = new CustomerImportDialog(_service);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override string GetPageTitle() => "Customers";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _historyButton = AppendToolbarButton("🧾 Purchase History", async (s, e) => await OnHistoryAsync(), 210);
            _historyButton.ToolTip = "Show purchase history for the selected customer";
            _historyButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _segmentFilter = CommercialListUi.AddFilterCombo(bar, "Segment", 210,
                "All", "VIP", "Regular", "New", "Churn Risk", "Dormant");
            _activeFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _segmentFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _activeFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Customers", BrandTheme.Primary),
                ("VIP Customers", BrandTheme.Warning),
                ("Loyalty Points", BrandTheme.Accent),
                ("Outstanding Balance", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Name / Code / Phone / Email...";
            _grid.SelectionChanged += (s, e) => _historyButton.Enabled = SelectedEntity != null;
            _grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex >= 0) await OnHistoryAsync();
            };
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _segmentFilter.SelectedIndex = 0;
                _activeFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("Code", "Code", 100),
                CommercialListUi.TextColumn("Name", "Customer Name", 230),
                CommercialListUi.TextColumn("Phone", "Phone", 140),
                CommercialListUi.TextColumn("Address", "Address", 240),
                CommercialListUi.TextColumn("CustomerType", "Type", 110),
                CommercialListUi.TextColumn("Segment", "Segment", 130),
                CommercialListUi.TextColumn("LoyaltyPoints", "Loyalty Points", 130),
                CommercialListUi.MoneyColumn("CreditLimit", "Credit Limit", 130),
                CommercialListUi.MoneyColumn("Outstanding", "Outstanding", 140),
                CommercialListUi.TextColumn("PurchaseCount", "Purchases", 100),
                CommercialListUi.MoneyColumn("TotalSpend", "Total Spend", 140),
                CommercialListUi.TextColumn("IsActive", "Status", 110)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Customer customer) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            _segments.TryGetValue(customer.Id, out var segment);

            switch (column)
            {
                case "Segment":
                    e.Value = segment == null
                        ? "—"
                        : segment.Segment == CustomerSegment.Vip
                            ? "★ VIP"
                            : FormLocalizer.Translate(SegmentLabel(segment.Segment));
                    e.FormattingApplied = true;
                    if (segment?.Segment == CustomerSegment.Vip)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                    else if (segment?.Segment == CustomerSegment.ChurnRisk)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "LoyaltyPoints":
                    e.Value = customer.LoyaltyPoints.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    break;
                case "CreditLimit":
                    e.Value = customer.CreditLimit is > 0
                        ? customer.CreditLimit.Value.ToString("#,##0")
                        : FormLocalizer.Translate("No Credit");
                    e.FormattingApplied = true;
                    break;
                case "Outstanding":
                    var balance = _outstandingByCustomer.TryGetValue(customer.Id, out var value) ? value : 0m;
                    e.Value = balance.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (balance > 0 && e.CellStyle != null)
                    {
                        e.CellStyle.ForeColor = BrandTheme.DangerText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "PurchaseCount":
                    e.Value = (segment?.PurchaseCount ?? 0).ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "TotalSpend":
                    e.Value = (segment?.TotalSpend ?? 0m).ToString("#,##0");
                    e.FormattingApplied = true;
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(customer.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, customer.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        private static string SegmentLabel(CustomerSegment segment) => segment switch
        {
            CustomerSegment.Vip => "VIP",
            CustomerSegment.Regular => "Regular",
            CustomerSegment.New => "New",
            CustomerSegment.ChurnRisk => "Churn Risk",
            _ => "Dormant"
        };

        protected override async Task<IEnumerable<Customer>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadInsightsAsync(all, cancellationToken);
            UpdateKpis(all);

            IEnumerable<Customer> filtered = all;
            if (_activeFilter.Text == "Active")
                filtered = filtered.Where(c => c.IsActive);
            else if (_activeFilter.Text == "Inactive")
                filtered = filtered.Where(c => !c.IsActive);

            if (_segmentFilter.Text != "All")
            {
                filtered = filtered.Where(c =>
                    _segments.TryGetValue(c.Id, out var result)
                    && SegmentLabel(result.Segment) == _segmentFilter.Text);
            }

            return filtered.OrderBy(c => c.Name).ToList();
        }

        private async Task LoadInsightsAsync(
            IReadOnlyList<Customer> customers, CancellationToken cancellationToken)
        {
            var sales = await _salesService.GetAllAsync(cancellationToken: cancellationToken);
            _salesByCustomer = sales
                .Where(s => s.Status == "Completed" && s.CustomerId > 0)
                .GroupBy(s => s.CustomerId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(s => s.SaleDate).ToList());

            var segmentation = _serviceProvider.GetService<ICustomerSegmentationService>();
            _segments = segmentation == null
                ? new Dictionary<int, CustomerSegmentResult>()
                : segmentation.Segment(customers.Select(c => new CustomerSegmentInput(
                        c.Id,
                        c.Name,
                        _salesByCustomer.TryGetValue(c.Id, out var purchases)
                            ? purchases.Select(s => new CustomerPurchase(
                                s.SaleDate.ToLocalTime(), s.NetAmount)).ToList()
                            : new List<CustomerPurchase>())))
                    .ToDictionary(r => r.CustomerId);

            _outstandingByCustomer = new Dictionary<int, decimal>();
            var outstandingService = _serviceProvider.GetService<IOutstandingService>();
            if (outstandingService != null)
            {
                var rows = await outstandingService.GetAllCustomerOutstandingAsync(cancellationToken);
                _outstandingByCustomer = rows
                    .Where(r => r.Status == "Open")
                    .GroupBy(r => r.CustomerId)
                    .ToDictionary(g => g.Key, g => g.Sum(r => r.Balance));
            }
        }

        private void UpdateKpis(IReadOnlyList<Customer> all)
        {
            if (_kpiValues.Length < 4) return;
            _kpiValues[0].Text = CommercialListUi.Count(all.Count(c => c.IsActive));
            _kpiValues[1].Text = CommercialListUi.Count(
                _segments.Values.Count(r => r.Segment == CustomerSegment.Vip));
            _kpiValues[2].Text = CommercialListUi.Count(all.Sum(c => c.LoyaltyPoints));
            _kpiValues[3].Text = CommercialListUi.Money(_outstandingByCustomer.Values.Sum());
        }

        private async Task OnHistoryAsync()
        {
            var customer = SelectedEntity;
            if (customer == null)
            {
                ShowInfo("Please select a customer.");
                return;
            }

            if (!_salesByCustomer.TryGetValue(customer.Id, out var purchases) || purchases.Count == 0)
            {
                ShowInfo("No purchases yet for this customer.");
                return;
            }

            using var dialog = new CustomerHistoryDialog(customer, purchases);
            dialog.ShowDialog(this);
            await Task.CompletedTask;
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<CustomerEditForm>();
            dialog.SalesService = _salesService;
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Customer();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Customer entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<CustomerEditForm>();
            dialog.SalesService = _salesService;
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

        /// <summary>Read-only purchase history for one customer.</summary>
        private sealed class CustomerHistoryDialog : AsyncFormBase
        {
            public CustomerHistoryDialog(Customer customer, IReadOnlyList<Sale> purchases)
            {
                Text = "Purchase History";
                Size = new Size(860, 620);
                MinimumSize = new Size(700, 460);
                StartPosition = FormStartPosition.CenterParent;
                BackColor = BrandTheme.Cream;
                ForeColor = BrandTheme.Text;

                var header = new NativeLabel
                {
                    Text = $"{customer.Name}  •  {customer.Phone ?? "—"}",
                    Dock = DockStyle.Top,
                    Height = 52,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = new Font(BrandTheme.FontFamily, 15F, FontStyle.Bold),
                    ForeColor = BrandTheme.PrimaryText,
                    Padding = new Padding(16, 10, 16, 6)
                };

                var summary = new NativeLabel
                {
                    Text = $"{purchases.Count:#,##0} purchases  •  {CommercialListUi.Money(purchases.Sum(s => s.NetAmount))}",
                    Dock = DockStyle.Top,
                    Height = 34,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = new Font(BrandTheme.FontFamily, 11F),
                    ForeColor = BrandTheme.MutedText,
                    Padding = new Padding(16, 2, 16, 8)
                };

                var grid = NativeGridHelper.CreateListGrid();
                grid.Columns.AddRange(new DataGridViewColumn[]
                {
                    CommercialListUi.TextColumn("InvoiceNo", "Invoice No", 160),
                    CommercialListUi.TextColumn("SaleDate", "Date", 170),
                    CommercialListUi.MoneyColumn("NetAmount", "Total", 150),
                    CommercialListUi.TextColumn("PaymentMethod", "Payment Method", 170),
                    CommercialListUi.TextColumn("Status", "Status", 140)
                });
                grid.CellFormatting += (s, e) =>
                {
                    if (e.RowIndex < 0 || grid.Rows[e.RowIndex].DataBoundItem is not Sale sale) return;
                    var column = grid.Columns[e.ColumnIndex].DataPropertyName;
                    if (column == "SaleDate")
                    {
                        e.Value = sale.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                        e.FormattingApplied = true;
                    }
                    else if (column == "Status")
                    {
                        e.Value = FormLocalizer.Translate(sale.Status ?? string.Empty);
                        e.FormattingApplied = true;
                        CommercialListUi.StatusBadge(e.CellStyle, sale.Status);
                    }
                };
                grid.DataSource = new SortableBindingList<Sale>(purchases);
                NativeGridHelper.FinalizeColumns<Sale>(grid);

                var closeButton = new NativeButton
                {
                    Text = "Close",
                    Width = 170,
                    Height = 52,
                    Dock = DockStyle.Bottom,
                    Margin = new Padding(12)
                };
                BrandTheme.StylePrimaryButton(closeButton);
                closeButton.Click += (s, e) => Close();

                var gridCard = new CardPanel
                {
                    Dock = DockStyle.Fill,
                    Padding = new Padding(10)
                };
                gridCard.Controls.Add(grid);

                Controls.Add(gridCard);
                Controls.Add(closeButton);
                Controls.Add(summary);
                Controls.Add(header);
            }
        }
    }
}
