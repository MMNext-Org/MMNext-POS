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
    /// Commercial POS Stock Transfers (Received) page: KPI header (transfers, pending,
    /// accepted, rejected), status filter, from/to location names,
    /// coloured status badge and touch-size Accept / Receive / Reject
    /// actions that move a Pending transfer to a terminal state.
    /// </summary>
    public partial class StarStockTransfersReceivedListPage : ListPage<StarStockTransferReceived, IStarStockTransferReceivedService>
    {
        private readonly IUserSession _userSession;
        private NativeButton _acceptButton = null!;
        private NativeButton _rejectButton = null!;
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, string> _locationNames = new();
        private bool _suppressFilterEvents;

        public StarStockTransfersReceivedListPage(
            IStarStockTransferReceivedService service,
            IUserSession userSession,
            IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        protected override string GetPageTitle() => "Stock Transfers (Received)";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            _acceptButton = AppendToolbarButton("✓ Accept / Receive", async (s, e) => await TransitionAsync("Accepted"), 170);
            _rejectButton = AppendToolbarButton("✕ Reject", async (s, e) => await TransitionAsync("Rejected"), 150);
            _acceptButton.Enabled = false;
            _rejectButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 210,
                "All", "Pending", "Accepted", "Rejected");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Transfers", BrandTheme.Primary),
                ("Pending", BrandTheme.Warning),
                ("Accepted", BrandTheme.Accent),
                ("Rejected", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Transfer No / Location...";
            _grid.SelectionChanged += (s, e) =>
            {
                var pending = SelectedEntity is { } t
                    && string.Equals(t.Status, "Pending", StringComparison.OrdinalIgnoreCase);
                _acceptButton.Enabled = pending;
                _rejectButton.Enabled = pending;
            };
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try { _statusCombo.SelectedIndex = 0; }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        /// <summary>
        /// Kept for MainForm compatibility: workflow buttons are now
        /// added in InitializeComponent, so this is a no-op.
        /// </summary>
        public void AddWorkflowButtons()
        {
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("TransferNo", "Transfer No", 170),
                CommercialListUi.TextColumn("FromLocationId", "From Location", 200),
                CommercialListUi.TextColumn("ToLocationId", "To Location", 200),
                CommercialListUi.TextColumn("TransferDate", "Transfer Date", 140),
                CommercialListUi.TextColumn("ReceivedDate", "Received Date", 140),
                CommercialListUi.TextColumn("Status", "Status", 150),
                CommercialListUi.TextColumn("Notes", "Notes", 260)
            });
        }

        private string LocationName(int id) =>
            _locationNames.TryGetValue(id, out var name) ? name : $"#{id}";

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not StarStockTransferReceived transfer) return;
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
                case "TransferDate":
                    e.Value = transfer.TransferDate.ToLocalTime().ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "ReceivedDate":
                    e.Value = transfer.ReceivedDate is DateTime done
                        ? done.ToLocalTime().ToString("yyyy-MM-dd")
                        : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(transfer.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    switch (transfer.Status)
                    {
                        case "Accepted":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                            break;
                        case "Rejected":
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                            break;
                        default:
                            CommercialListUi.Badge(e.CellStyle, BrandTheme.Warning, BrandTheme.WarningText);
                            break;
                    }
                    break;
            }
        }

        protected override async Task<IEnumerable<StarStockTransferReceived>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = (await _service.GetAllAsync(cancellationToken)).ToList();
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

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(
                    all.Count(t => string.Equals(t.Status, "Pending", StringComparison.OrdinalIgnoreCase)));
                _kpiValues[2].Text = CommercialListUi.Count(
                    all.Count(t => string.Equals(t.Status, "Accepted", StringComparison.OrdinalIgnoreCase)));
                _kpiValues[3].Text = CommercialListUi.Count(
                    all.Count(t => string.Equals(t.Status, "Rejected", StringComparison.OrdinalIgnoreCase)));
            }

            IEnumerable<StarStockTransferReceived> filtered = all;
            if (_statusCombo.Text != "All")
                filtered = filtered.Where(t =>
                    string.Equals(t.Status, _statusCombo.Text, StringComparison.OrdinalIgnoreCase));
            return filtered.OrderByDescending(t => t.TransferDate).ToList();
        }

        protected override IQueryable<StarStockTransferReceived> ApplySearchFilter(
            IQueryable<StarStockTransferReceived> query, string searchText)
        {
            if (string.IsNullOrWhiteSpace(searchText)) return query;
            var kw = searchText.ToLowerInvariant();
            return query.Where(t =>
                (t.TransferNo ?? string.Empty).ToLowerInvariant().Contains(kw) ||
                LocationName(t.FromLocationId).ToLowerInvariant().Contains(kw) ||
                LocationName(t.ToLocationId).ToLowerInvariant().Contains(kw));
        }

        private async Task TransitionAsync(string newStatus)
        {
            await RunAsync(async ct =>
            {
                var selected = SelectedEntity;
                if (selected == null)
                {
                    ShowInfo("Select a transfer first.");
                    return;
                }

                if (!string.Equals(selected.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    ShowInfo($"Transfer {selected.TransferNo} is already {selected.Status}.");
                    return;
                }

                if (!ShowConfirm($"{newStatus} transfer {selected.TransferNo}?"))
                    return;

                selected.Status = newStatus;
                if (newStatus == "Accepted")
                    selected.ReceivedDate = DateTime.UtcNow;
                selected.ReceivedByUserId = _userSession.CurrentUser?.Id;

                await _service.UpdateAsync(selected, ct);
                await LoadAsync(ct);
            });
        }

        protected override async Task OnNewAsync()
        {
            using var dialog = _serviceProvider.GetRequiredService<StarStockTransferReceivedEditForm>();
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                var entity = new StarStockTransferReceived();
                dialog.SaveEntityData(entity);
                await _service.AddAsync(entity, CancellationToken);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(StarStockTransferReceived entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<StarStockTransferReceivedEditForm>();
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
