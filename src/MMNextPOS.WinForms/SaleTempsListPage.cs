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
    /// Commercial POS sale-drafts page: KPI header (open drafts, draft
    /// value, stale drafts older than a day, today's drafts), status /
    /// age filters, age badge with stale warning, and Resume / Delete
    /// actions. Resume reopens the draft in the New Sale screen exactly
    /// like the Sales page Resume Draft button.
    /// </summary>
    public partial class SaleTempsListPage : ListPage<SaleTemp, ISaleTempService>
    {
        /// <summary>Drafts older than this are flagged stale.</summary>
        private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(24);

        private NativeButton _resumeButton = null!;
        private NativeComboBoxEdit _draftStatusFilter = null!;
        private NativeComboBoxEdit _ageFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private Dictionary<int, int> _itemCounts = new();
        private bool _suppressFilterEvents;

        public SaleTempsListPage(ISaleTempService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Sale Drafts";

        // Drafts are created from the sale screen (Hold), not here; the
        // generic Edit dialog stays for correcting customer details.
        protected override bool ShowNewButton => false;

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Draft", "Finalized", "Voided" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _resumeButton = AppendToolbarButton("▶ Resume Draft", async (s, e) => await OnResumeAsync(), 190);
            BrandTheme.StylePayButton(_resumeButton);
            _resumeButton.Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
            _resumeButton.ToolTip = "Resume the selected draft in the sale screen";
            _resumeButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _draftStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Draft", "Finalized", "Voided");
            _ageFilter = CommercialListUi.AddFilterCombo(bar, "Age", 210,
                "All", "Today", "Stale (over 24h)");
            _draftStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _draftStatusFilter.Text == "All" ? string.Empty : _draftStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };
            _ageFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Open Drafts", BrandTheme.Primary),
                ("Draft Value", BrandTheme.Accent),
                ("Stale Drafts", BrandTheme.Danger),
                ("Today's Drafts", BrandTheme.Warning));

            _searchBox.Properties.NullValuePrompt = "🔍 Customer / Phone / Notes...";
            _grid.SelectionChanged += (s, e) => UpdateActionButtons();
            _grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex >= 0) await OnResumeAsync();
            };
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_draftStatusFilter.Text != text) _draftStatusFilter.Text = text;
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
                _draftStatusFilter.SelectedIndex = 0;
                _ageFilter.SelectedIndex = 0;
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
                CommercialListUi.TextColumn("Id", "Draft #", 90),
                CommercialListUi.TextColumn("CustomerName", "Customer", 210),
                CommercialListUi.TextColumn("CustomerPhone", "Phone", 140),
                CommercialListUi.TextColumn("ItemCount", "Items", 80),
                CommercialListUi.TextColumn("SaleDate", "Saved At", 160),
                CommercialListUi.TextColumn("Age", "Age", 130),
                CommercialListUi.MoneyColumn("TotalAmount", "Subtotal", 120),
                CommercialListUi.MoneyColumn("DiscountAmount", "Discount", 110),
                CommercialListUi.MoneyColumn("TaxAmount", "Tax", 100),
                CommercialListUi.MoneyColumn("NetAmount", "Net Total", 130),
                CommercialListUi.TextColumn("Status", "Status", 130),
                CommercialListUi.TextColumn("Notes", "Notes", 220)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not SaleTemp draft) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            var age = DateTime.Now - draft.SaleDate.ToLocalTime();
            var stale = draft.Status == "Draft" && age > StaleAfter;

            switch (column)
            {
                case "Id":
                    e.Value = $"#{draft.Id}";
                    e.FormattingApplied = true;
                    break;
                case "CustomerName":
                    e.Value = string.IsNullOrWhiteSpace(draft.CustomerName)
                        ? FormLocalizer.Translate("Walk-in")
                        : draft.CustomerName;
                    e.FormattingApplied = true;
                    break;
                case "ItemCount":
                    e.Value = _itemCounts.TryGetValue(draft.Id, out var count) ? count.ToString() : "—";
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "SaleDate":
                    e.Value = draft.SaleDate.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
                    e.FormattingApplied = true;
                    break;
                case "Age":
                    e.Value = stale
                        ? "⚠ " + FormLocalizer.Translate("Stale")
                        : FormatAge(age);
                    e.FormattingApplied = true;
                    if (stale) CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    else if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "NetAmount":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(draft.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, draft.Status);
                    break;
            }
        }

        private static string FormatAge(TimeSpan age)
        {
            if (age.TotalMinutes < 60) return $"{Math.Max(0, (int)age.TotalMinutes)} min";
            if (age.TotalHours < 24) return $"{(int)age.TotalHours} h {age.Minutes} min";
            return $"{(int)age.TotalDays} d {age.Hours} h";
        }

        private void UpdateActionButtons()
        {
            var draft = SelectedEntity;
            _resumeButton.Enabled = draft != null && draft.Status == "Draft";
        }

        protected override async Task<IEnumerable<SaleTemp>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            UpdateKpis(all);
            await LoadItemCountsAsync(all, cancellationToken);

            IEnumerable<SaleTemp> filtered = all;
            filtered = _ageFilter.Text switch
            {
                "Today" => filtered.Where(d => d.SaleDate.ToLocalTime().Date == DateTime.Today),
                "Stale (over 24h)" => filtered.Where(d =>
                    d.Status == "Draft" && DateTime.Now - d.SaleDate.ToLocalTime() > StaleAfter),
                _ => filtered
            };
            return filtered.OrderByDescending(d => d.SaleDate).ToList();
        }

        private void UpdateKpis(IReadOnlyList<SaleTemp> all)
        {
            if (_kpiValues.Length < 4) return;
            var open = all.Where(d => d.Status == "Draft").ToList();
            _kpiValues[0].Text = CommercialListUi.Count(open.Count);
            _kpiValues[1].Text = CommercialListUi.Money(open.Sum(d => d.NetAmount));
            _kpiValues[2].Text = CommercialListUi.Count(open.Count(d =>
                DateTime.Now - d.SaleDate.ToLocalTime() > StaleAfter));
            _kpiValues[3].Text = CommercialListUi.Count(all.Count(d =>
                d.SaleDate.ToLocalTime().Date == DateTime.Today));
        }

        private async Task LoadItemCountsAsync(
            IReadOnlyList<SaleTemp> drafts, CancellationToken cancellationToken)
        {
            _itemCounts = new Dictionary<int, int>();
            var detailService = _serviceProvider.GetService<ISaleTempDetailService>();
            if (detailService == null) return;
            foreach (var draft in drafts.Take(200))
            {
                var details = await detailService.GetBySaleTempIdAsync(draft.Id, cancellationToken);
                _itemCounts[draft.Id] = details.Sum(d => d.Quantity);
            }
        }

        protected override IQueryable<SaleTemp> ApplyStatusFilter(IQueryable<SaleTemp> query, string status) =>
            query.Where(d => d.Status == status);

        protected override IQueryable<SaleTemp> ApplyDateFromFilter(IQueryable<SaleTemp> query, DateTime dateFrom) =>
            query.Where(d => d.SaleDate >= dateFrom);

        protected override IQueryable<SaleTemp> ApplyDateToFilter(IQueryable<SaleTemp> query, DateTime dateTo) =>
            query.Where(d => d.SaleDate <= dateTo);

        private async Task OnResumeAsync()
        {
            var draft = SelectedEntity;
            if (draft == null)
            {
                ShowInfo("Please select a draft to resume.");
                return;
            }
            if (draft.Status != "Draft")
            {
                ShowInfo("Only open drafts can be resumed.");
                return;
            }

            var newSaleForm = _serviceProvider.GetRequiredService<NewSaleForm>();
            newSaleForm.SetDraft(draft);
            if (newSaleForm.ShowDialog(this) == DialogResult.OK)
                await LoadAsync();
        }

        protected override async Task OnEditAsync(SaleTemp entity)
        {
            using var dialog = _serviceProvider.GetRequiredService<SaleTempEditForm>();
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
