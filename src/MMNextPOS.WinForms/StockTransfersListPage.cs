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
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    /// <summary>
    /// Commercial POS stock transfers page: KPI header (transfers, in
    /// transit, received, pending/draft), status filter, from/to
    /// location names, item count and transfer value, coloured status
    /// badge (draft / in transit / partially received / received /
    /// cancelled) and a Receive action that receives the full shipped
    /// quantity through the existing transfer service.
    /// </summary>
    public partial class StockTransfersListPage : ListPage<StockTransfer, IStockTransferService>
    {
        private NativeButton _receiveButton = null!;
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _locationNames = new();
        private Dictionary<int, (int Items, decimal Value)> _detailStats = new();
        private bool _suppressFilterEvents;

        public StockTransfersListPage(IStockTransferService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Stock Transfers";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            _receiveButton = AppendToolbarButton("📥 Receive", async (s, e) => await OnReceiveAsync(), 160);
            _receiveButton.ToolTip = "Receive the selected in-transit transfer in full";
            _receiveButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 240,
                "All", "Draft", "In Transit", "Partially Received", "Received", "Cancelled");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Transfers", BrandTheme.Primary),
                ("In Transit", BrandTheme.Warning),
                ("Received", BrandTheme.Accent),
                ("Draft", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Transfer # / Location...";
            _grid.SelectionChanged += (s, e) => _receiveButton.Enabled =
                SelectedEntity is { } t
                && (t.Status == "InTransit" || t.Status == "PartiallyReceived");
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
                CommercialListUi.TextColumn("TransferNo", "Transfer #", 150),
                CommercialListUi.TextColumn("FromLocationId", "From Location", 190),
                CommercialListUi.TextColumn("ToLocationId", "To Location", 190),
                CommercialListUi.TextColumn("ItemCount", "Items", 90),
                CommercialListUi.MoneyColumn("TransferValue", "Transfer Value", 150),
                CommercialListUi.TextColumn("TransferDate", "Transfer Date", 140),
                CommercialListUi.TextColumn("ReceivedDate", "Received Date", 140),
                CommercialListUi.TextColumn("Status", "Status", 170)
            });
        }

        private static string StatusLabel(string? status) => status switch
        {
            "InTransit" => "In Transit",
            "PartiallyReceived" => "Partially Received",
            _ => status ?? string.Empty
        };

        private string LocationName(int id) =>
            _locationNames.TryGetValue(id, out var name) ? name : $"#{id}";

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not StockTransfer transfer) return;
            _detailStats.TryGetValue(transfer.Id, out var stats);
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "FromLocationId":
                    e.Value = LocationName(transfer.FromLocationId);
                    e.FormattingApplied = true;
                    break;
                case "ToLocationId":
                    e.Value = LocationName(transfer.ToLocationId);
                    e.FormattingApplied = true;
                    break;
                case "ItemCount":
                    e.Value = stats.Items.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    }
                    break;
                case "TransferValue":
                    e.Value = stats.Value.ToString("#,##0");
                    e.FormattingApplied = true;
                    break;
                case "TransferDate":
                    e.Value = transfer.TransferDate.ToLocalTime().ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "ReceivedDate":
                    e.Value = transfer.ReceivedDate is DateTime received
                        ? received.ToLocalTime().ToString("yyyy-MM-dd")
                        : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(StatusLabel(transfer.Status));
                    e.FormattingApplied = true;
                    switch (transfer.Status)
                    {
                        case "Received":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "InTransit":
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

        protected override async Task<IEnumerable<StockTransfer>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetTransfersAsync(cancellationToken: cancellationToken)).ToList();
            await LoadLookupsAsync(all, cancellationToken);

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(
                    all.Count(t => t.Status is "InTransit" or "PartiallyReceived"));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(t => t.Status == "Received"));
                _kpiValues[3].Text = CommercialListUi.Count(
                    all.Count(t => t.Status == "Draft"));
            }

            IEnumerable<StockTransfer> filtered = all;
            if (_statusCombo.Text != "All")
                filtered = filtered.Where(t => StatusLabel(t.Status) == _statusCombo.Text);
            return filtered.OrderByDescending(t => t.TransferDate).ToList();
        }

        private async Task LoadLookupsAsync(List<StockTransfer> all, CancellationToken cancellationToken)
        {
            try
            {
                var locationService = _serviceProvider.GetService<ILocationService>();
                if (locationService != null)
                {
                    var locations = await locationService.GetAllAsync(cancellationToken);
                    _locationNames = locations.ToDictionary(l => l.Id, l => l.Name);
                }
            }
            catch
            {
                // Names are display-only; never block the list.
            }

            _detailStats = new Dictionary<int, (int, decimal)>();
            foreach (var transfer in all)
            {
                try
                {
                    var details = await _service.GetTransferDetailsAsync(transfer.Id, cancellationToken);
                    _detailStats[transfer.Id] = (
                        details.Count,
                        details.Sum(d => d.Quantity * d.UnitPrice));
                }
                catch
                {
                    // Item/value stats are best-effort display data.
                }
            }
        }

        protected override IQueryable<StockTransfer> ApplySearchFilter(
            IQueryable<StockTransfer> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(t =>
                (t.TransferNo ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                LocationName(t.FromLocationId).ToLowerInvariant().Contains(kw) ||
                LocationName(t.ToLocationId).ToLowerInvariant().Contains(kw));
        }

        private async Task OnReceiveAsync()
        {
            var transfer = SelectedEntity;
            if (transfer == null)
            {
                ShowInfo("Select a transfer first.");
                return;
            }
            if (transfer.Status is not ("InTransit" or "PartiallyReceived"))
            {
                ShowInfo($"Transfer {transfer.TransferNo} is {StatusLabel(transfer.Status)} and cannot be received.");
                return;
            }
            if (!ShowConfirm($"Receive transfer {transfer.TransferNo} in full at {LocationName(transfer.ToLocationId)}?"))
                return;

            var details = await _service.GetTransferDetailsAsync(transfer.Id, CancellationToken);
            var items = details
                .Select(d => (d.Id, Math.Max(d.Quantity - (d.ReceivedQuantity ?? 0), 0), d.SerialNumber))
                .Where(i => i.Item2 > 0)
                .ToList();
            var userId = _serviceProvider.GetService<IUserSession>()?.CurrentUser?.Id ?? 1;
            await _service.ReceiveTransferAsync(transfer.Id, items, userId, CancellationToken);
            await LoadAsync();
            ShowInfo($"Transfer {transfer.TransferNo} received.");
        }

        protected override async Task OnNewAsync()
        {
            var locationRepo = _serviceProvider.GetService(typeof(ILocationRepository)) as ILocationRepository;
            var productRepo = _serviceProvider.GetService(typeof(IProductRepository)) as IProductRepository;
            var detailRepo = _serviceProvider.GetService(typeof(IStockTransferDetailRepository)) as IStockTransferDetailRepository;
            var unitOfWork = _serviceProvider.GetService(typeof(IUnitOfWork)) as IUnitOfWork;
            var auditService = _serviceProvider.GetService(typeof(IAuditService)) as MMNextPOS.Application.Services.IAuditService;

            if (locationRepo == null || productRepo == null || detailRepo == null || unitOfWork == null || auditService == null)
            {
                ShowError("Transfer services not available.");
                return;
            }

            var transferNo = await _service.GenerateTransferNumberAsync(CancellationToken.None);
            var transfer = new StockTransfer
            {
                TransferNo = transferNo,
                Status = "Draft",
                TransferDate = DateTime.UtcNow
            };

            using var form = new StockTransferEditForm(transfer, _service, locationRepo, productRepo, detailRepo, unitOfWork, auditService);
            if (form.ShowDialog() == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StockTransfer entity)
        {
            var locationRepo = _serviceProvider.GetService(typeof(ILocationRepository)) as ILocationRepository;
            var productRepo = _serviceProvider.GetService(typeof(IProductRepository)) as IProductRepository;
            var detailRepo = _serviceProvider.GetService(typeof(IStockTransferDetailRepository)) as IStockTransferDetailRepository;
            var unitOfWork = _serviceProvider.GetService(typeof(IUnitOfWork)) as IUnitOfWork;
            var auditService = _serviceProvider.GetService(typeof(IAuditService)) as MMNextPOS.Application.Services.IAuditService;

            if (locationRepo == null || productRepo == null || detailRepo == null || unitOfWork == null || auditService == null)
            {
                ShowError("Transfer services not available.");
                return;
            }

            using var form = new StockTransferEditForm(entity, _service, locationRepo, productRepo, detailRepo, unitOfWork, auditService);
            if (form.ShowDialog() == DialogResult.OK)
            {
                await LoadAsync();
            }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            var userId = _serviceProvider.GetService<IUserSession>()?.CurrentUser?.Id ?? 1;
            await _service.CancelTransferAsync(id, userId, "User deleted", cancellationToken);
        }
    }
}
