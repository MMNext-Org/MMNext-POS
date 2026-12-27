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
    /// Commercial POS suppliers page: KPI header (active suppliers,
    /// total payable, suppliers with a balance, total purchase value),
    /// status / balance filters, contact details, credit limit, payment
    /// terms, purchase count / value, outstanding balance (payable) and
    /// active badge per supplier, plus a purchase-history dialog.
    /// Balance follows the Purchases page: open supplier-outstanding
    /// rows where a purchase has them, otherwise NetAmount - PaidAmount,
    /// plus standalone outstanding entries not tied to a listed
    /// purchase. A negative balance is supplier credit (prepayment).
    /// </summary>
    public partial class SuppliersListPage : ListPage<Supplier, ISupplierService>
    {
        private readonly IPurchaseService _purchaseService;

        private NativeButton _historyButton = null!;
        private NativeComboBoxEdit _activeFilter = null!;
        private NativeComboBoxEdit _balanceFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, List<Purchase>> _purchasesBySupplier = new();
        private Dictionary<int, decimal> _balanceBySupplier = new();
        private Dictionary<int, decimal> _payableByPurchase = new();
        private bool _suppressFilterEvents;

        public SuppliersListPage(ISupplierService service, IPurchaseService purchaseService, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        }

        /// <summary>
        /// Adds the "Import CSV" toolbar button (Admin/Manager only - controlled by MainForm).
        /// Opens the bulk supplier import dialog and reloads the grid on success.
        /// </summary>
        public void AddImportButton()
        {
            AppendToolbarButton("Import CSV", async (s, e) => await OpenImportDialogAsync());
        }

        private async Task OpenImportDialogAsync()
        {
            using var dialog = new SupplierImportDialog(_service);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override string GetPageTitle() => "Suppliers";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Active", "Inactive" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _historyButton = AppendToolbarButton("🧾 Purchase History", async (s, e) => await OnHistoryAsync(), 210);
            _historyButton.ToolTip = "Show purchase history for the selected supplier";
            _historyButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _activeFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Active", "Inactive");
            _balanceFilter = CommercialListUi.AddFilterCombo(bar, "Balance", 220,
                "All", "With Balance", "No Balance");

            _activeFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _activeFilter.Text == "All" ? string.Empty : _activeFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };
            _balanceFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Active Suppliers", BrandTheme.Primary),
                ("Total Payable", BrandTheme.Danger),
                ("With Balance", BrandTheme.Warning),
                ("Total Purchase Value", BrandTheme.Accent));

            _searchBox.Properties.NullValuePrompt = "🔍 Name / Code / Contact / Phone / Email...";
            _grid.SelectionChanged += (s, e) => _historyButton.Enabled = SelectedEntity != null;
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_activeFilter.Text != text) _activeFilter.Text = text;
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
                _activeFilter.SelectedIndex = 0;
                _balanceFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("Name", "Supplier Name", 230),
                CommercialListUi.TextColumn("ContactPerson", "Contact Person", 170),
                CommercialListUi.TextColumn("Phone", "Phone", 140),
                CommercialListUi.TextColumn("Email", "Email", 200),
                CommercialListUi.TextColumn("City", "City", 120),
                CommercialListUi.MoneyColumn("CreditLimit", "Credit Limit", 130),
                CommercialListUi.TextColumn("PaymentTermDays", "Payment Terms", 140),
                CommercialListUi.TextColumn("PurchaseCount", "Purchases", 100),
                CommercialListUi.MoneyColumn("TotalPurchases", "Total Purchases", 150),
                CommercialListUi.MoneyColumn("Balance", "Balance (Payable)", 170),
                CommercialListUi.TextColumn("IsActive", "Status", 110)
            });
        }

        private List<Purchase> PurchasesFor(int supplierId) =>
            _purchasesBySupplier.TryGetValue(supplierId, out var purchases)
                ? purchases
                : new List<Purchase>();

        private decimal BalanceFor(int supplierId) =>
            _balanceBySupplier.TryGetValue(supplierId, out var balance) ? balance : 0m;

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not Supplier supplier) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            var purchases = PurchasesFor(supplier.Id);

            switch (column)
            {
                case "CreditLimit":
                    e.Value = supplier.CreditLimit is > 0
                        ? supplier.CreditLimit.Value.ToString("#,##0")
                        : "—";
                    e.FormattingApplied = true;
                    break;
                case "PaymentTermDays":
                    e.Value = supplier.PaymentTermDays > 0
                        ? $"{supplier.PaymentTermDays} {FormLocalizer.Translate("days")}"
                        : FormLocalizer.Translate("Immediate");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "PurchaseCount":
                    e.Value = purchases.Count(p => p.Status != "Cancelled").ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "TotalPurchases":
                    e.Value = purchases
                        .Where(p => p.Status != "Cancelled")
                        .Sum(p => p.NetAmount)
                        .ToString("#,##0");
                    e.FormattingApplied = true;
                    break;
                case "Balance":
                    var balance = BalanceFor(supplier.Id);
                    e.Value = balance.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null && balance != 0)
                    {
                        e.CellStyle.ForeColor = balance > 0 ? BrandTheme.DangerText : BrandTheme.PrimaryText;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(supplier.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, supplier.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        protected override async Task<IEnumerable<Supplier>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            await LoadInsightsAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<Supplier> filtered = all;
            if (_balanceFilter.Text == "With Balance")
                filtered = filtered.Where(s => BalanceFor(s.Id) > 0);
            else if (_balanceFilter.Text == "No Balance")
                filtered = filtered.Where(s => BalanceFor(s.Id) <= 0);

            return filtered.OrderBy(s => s.Name).ToList();
        }

        private async Task LoadInsightsAsync(CancellationToken cancellationToken)
        {
            var purchases = await _purchaseService.GetAllAsync(cancellationToken);
            _purchasesBySupplier = purchases
                .Where(p => p.SupplierId > 0)
                .GroupBy(p => p.SupplierId)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.PurchaseDate).ToList());

            var openPayableByPurchase = new Dictionary<int, decimal>();
            var purchasesWithOutstandingRows = new HashSet<int>();
            var standaloneBySupplier = new Dictionary<int, decimal>();
            var outstandingService = _serviceProvider.GetService<IOutstandingService>();
            if (outstandingService != null)
            {
                var purchaseIds = purchases.Select(p => p.Id).ToHashSet();
                var rows = await outstandingService.GetAllSupplierOutstandingAsync(cancellationToken);
                foreach (var row in rows)
                {
                    if (row.PurchaseId is > 0 && purchaseIds.Contains(row.PurchaseId.Value))
                    {
                        purchasesWithOutstandingRows.Add(row.PurchaseId.Value);
                        if (row.Status == "Open" && row.Balance > 0)
                        {
                            openPayableByPurchase[row.PurchaseId.Value] =
                                openPayableByPurchase.TryGetValue(row.PurchaseId.Value, out var sum)
                                    ? sum + row.Balance
                                    : row.Balance;
                        }
                    }
                    else if (row.Status is "Open" or "Credit")
                    {
                        // Not tied to a listed purchase (manual entry,
                        // prepayment credit, or a deleted purchase).
                        standaloneBySupplier[row.SupplierId] =
                            standaloneBySupplier.TryGetValue(row.SupplierId, out var sum)
                                ? sum + row.Balance
                                : row.Balance;
                    }
                }
            }

            _payableByPurchase = new Dictionary<int, decimal>();
            _balanceBySupplier = new Dictionary<int, decimal>(standaloneBySupplier);
            foreach (var purchase in purchases.Where(p => p.SupplierId > 0))
            {
                decimal payable;
                if (purchase.Status == "Cancelled")
                    payable = 0m;
                else if (purchasesWithOutstandingRows.Contains(purchase.Id))
                    payable = openPayableByPurchase.TryGetValue(purchase.Id, out var open) ? open : 0m;
                else if (purchase.Status == "Returned")
                    payable = 0m;
                else
                    payable = Math.Max(purchase.NetAmount - purchase.PaidAmount, 0m);

                _payableByPurchase[purchase.Id] = payable;
                _balanceBySupplier[purchase.SupplierId] =
                    _balanceBySupplier.TryGetValue(purchase.SupplierId, out var balance)
                        ? balance + payable
                        : payable;
            }
        }

        private void UpdateKpis(IReadOnlyList<Supplier> all)
        {
            if (_kpiValues.Length < 4) return;
            _kpiValues[0].Text = CommercialListUi.Count(all.Count(s => s.IsActive));
            _kpiValues[1].Text = CommercialListUi.Money(
                all.Sum(s => Math.Max(BalanceFor(s.Id), 0m)));
            _kpiValues[2].Text = CommercialListUi.Count(
                all.Count(s => BalanceFor(s.Id) > 0));
            _kpiValues[3].Text = CommercialListUi.Money(_purchasesBySupplier.Values
                .SelectMany(p => p)
                .Where(p => p.Status != "Cancelled")
                .Sum(p => p.NetAmount));
        }

        protected override IQueryable<Supplier> ApplyStatusFilter(IQueryable<Supplier> query, string status) =>
            status switch
            {
                "Active" => query.Where(s => s.IsActive),
                "Inactive" => query.Where(s => !s.IsActive),
                _ => query
            };

        private async Task OnHistoryAsync()
        {
            var supplier = SelectedEntity;
            if (supplier == null)
            {
                ShowInfo("Please select a supplier.");
                return;
            }

            var purchases = PurchasesFor(supplier.Id);
            if (purchases.Count == 0)
            {
                ShowInfo("No purchases yet for this supplier.");
                return;
            }

            using var dialog = new SupplierHistoryDialog(supplier, purchases, _payableByPurchase);
            dialog.ShowDialog(this);
            await Task.CompletedTask;
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<SupplierEditForm>();
            dialog.PurchaseService = _purchaseService;
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new Supplier();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(Supplier entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<SupplierEditForm>();
            dialog.PurchaseService = _purchaseService;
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

        /// <summary>Read-only purchase history for one supplier.</summary>
        private sealed class SupplierHistoryDialog : AsyncFormBase
        {
            public SupplierHistoryDialog(
                Supplier supplier,
                IReadOnlyList<Purchase> purchases,
                IReadOnlyDictionary<int, decimal> payableByPurchase)
            {
                Text = "Purchase History";
                Size = new Size(940, 620);
                MinimumSize = new Size(760, 460);
                StartPosition = FormStartPosition.CenterParent;
                BackColor = BrandTheme.Cream;
                ForeColor = BrandTheme.Text;

                var contact = string.Join("  •  ", new[]
                    {
                        supplier.ContactPerson,
                        supplier.Phone,
                        supplier.Email
                    }.Where(v => !string.IsNullOrWhiteSpace(v)));
                var header = new NativeLabel
                {
                    Text = string.IsNullOrWhiteSpace(contact)
                        ? supplier.Name
                        : $"{supplier.Name}  •  {contact}",
                    Dock = DockStyle.Top,
                    Height = 52,
                    AutoSizeMode = NativeLabelAutoSizeMode.None,
                    Font = new Font(BrandTheme.FontFamily, 15F, FontStyle.Bold),
                    ForeColor = BrandTheme.PrimaryText,
                    Padding = new Padding(16, 10, 16, 6)
                };

                var live = purchases.Where(p => p.Status != "Cancelled").ToList();
                var summary = new NativeLabel
                {
                    Text = $"{live.Count:#,##0} purchases  •  "
                        + $"{CommercialListUi.Money(live.Sum(p => p.NetAmount))}  •  "
                        + $"{FormLocalizer.Translate("Outstanding Payable")} "
                        + $"{CommercialListUi.Money(live.Sum(p =>
                            payableByPurchase.TryGetValue(p.Id, out var payable) ? payable : 0m))}",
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
                    CommercialListUi.TextColumn("InvoiceNo", "PO / Invoice #", 170),
                    CommercialListUi.TextColumn("PurchaseDate", "Purchase Date", 170),
                    CommercialListUi.MoneyColumn("NetAmount", "Net Amount", 150),
                    CommercialListUi.MoneyColumn("PaidAmount", "Paid", 140),
                    CommercialListUi.MoneyColumn("OutstandingPayable", "Outstanding Payable", 180),
                    CommercialListUi.TextColumn("Status", "Status", 170)
                });
                grid.CellFormatting += (s, e) =>
                {
                    if (e.RowIndex < 0 || grid.Rows[e.RowIndex].DataBoundItem is not Purchase purchase) return;
                    var column = grid.Columns[e.ColumnIndex].DataPropertyName;
                    switch (column)
                    {
                        case "InvoiceNo":
                            e.Value = string.IsNullOrWhiteSpace(purchase.InvoiceNo)
                                ? $"#{purchase.Id}"
                                : purchase.InvoiceNo;
                            e.FormattingApplied = true;
                            break;
                        case "PurchaseDate":
                            e.Value = purchase.PurchaseDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                            e.FormattingApplied = true;
                            break;
                        case "OutstandingPayable":
                            var payable = payableByPurchase.TryGetValue(purchase.Id, out var value)
                                ? value
                                : 0m;
                            e.Value = payable.ToString("#,##0");
                            e.FormattingApplied = true;
                            if (payable > 0 && e.CellStyle != null)
                            {
                                e.CellStyle.ForeColor = BrandTheme.DangerText;
                                e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                            }
                            break;
                        case "Status":
                            e.Value = FormLocalizer.Translate(
                                purchase.Status == "PartiallyReceived"
                                    ? "Partially Received"
                                    : purchase.Status ?? string.Empty);
                            e.FormattingApplied = true;
                            CommercialListUi.StatusBadge(
                                e.CellStyle,
                                purchase.Status == "Received" ? "Completed" : purchase.Status);
                            break;
                    }
                };
                grid.DataSource = new SortableBindingList<Purchase>(purchases);
                NativeGridHelper.FinalizeColumns<Purchase>(grid);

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
