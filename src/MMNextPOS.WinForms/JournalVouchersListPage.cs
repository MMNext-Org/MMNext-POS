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
    /// Commercial POS journal-vouchers page: KPI header (total debit /
    /// credit over non-voided vouchers, draft count, unbalanced count),
    /// period / status filters, per-voucher debit = credit balance
    /// check with a Balanced / Not Balanced badge, and status badges.
    /// Post / Void workflow and the Draft-only edit/delete rules are
    /// unchanged; the buttons simply enable only when the selected
    /// voucher's status allows the action.
    /// </summary>
    public partial class JournalVouchersListPage : ListPage<JournalVoucher, IJournalVoucherService>
    {
        // Same tolerance the posting rule uses (JournalVoucherService).
        private const decimal BalanceTolerance = 0.0001m;

        private NativeButton _postButton = null!;
        private NativeButton _voidButton = null!;
        private NativeComboBoxEdit _periodFilter = null!;
        private NativeComboBoxEdit _voucherStatusFilter = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;

        public JournalVouchersListPage(IJournalVoucherService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Journal Vouchers";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();

            // Restrict the advanced status filter to voucher-relevant
            // values and keep it in sync with the visible status combo.
            _statusFilter.Properties.Items.Clear();
            _statusFilter.Properties.Items.AddRange(new[] { "All", "Draft", "Posted", "Voided" });
            _statusFilter.SelectedIndex = 0;
            _statusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            // Workflow buttons: Post / Void (single-row status updates,
            // no transaction needed), touch-size like the base toolbar.
            _postButton = AppendToolbarButton("✓ Post", PostSelected_Click, 140);
            BrandTheme.StylePrimaryButton(_postButton);
            _postButton.Font = new Font(BrandTheme.FontFamily, 12F, FontStyle.Bold);
            _postButton.ToolTip = "Post the selected draft voucher";
            _postButton.Enabled = false;

            _voidButton = AppendToolbarButton("✕ Void", VoidSelected_Click, 140);
            BrandTheme.StyleDangerOutlineButton(_voidButton);
            _voidButton.ToolTip = "Void the selected voucher";
            _voidButton.Enabled = false;

            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _periodFilter = CommercialListUi.AddFilterCombo(bar, "Period", 190,
                "All", "Today", "This Week", "This Month");
            _voucherStatusFilter = CommercialListUi.AddFilterCombo(bar, "Status", 190,
                "All", "Draft", "Posted", "Voided");

            _periodFilter.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _voucherStatusFilter.EditValueChanged += (s, e) =>
            {
                if (_suppressFilterEvents) return;
                _filterStatus = _voucherStatusFilter.Text == "All" ? string.Empty : _voucherStatusFilter.Text;
                SyncStatusCombo(_filterStatus);
                _ = LoadAsync();
            };

            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Total Debit", BrandTheme.Primary),
                ("Total Credit", BrandTheme.Accent),
                ("Draft Vouchers", BrandTheme.Warning),
                ("Unbalanced Vouchers", BrandTheme.Danger));

            _searchBox.Properties.NullValuePrompt = "🔍 Voucher # / Reference / Description...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        private void SyncStatusCombo(string status)
        {
            _suppressFilterEvents = true;
            try
            {
                var text = string.IsNullOrEmpty(status) ? "All" : status;
                if (_voucherStatusFilter.Text != text) _voucherStatusFilter.Text = text;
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
                _voucherStatusFilter.SelectedIndex = 0;
            }
            finally
            {
                _suppressFilterEvents = false;
            }
            base.ClearFilters();
        }

        protected override void OnSelectionChanged(object? sender, EventArgs e)
        {
            base.OnSelectionChanged(sender, e);
            var entity = SelectedEntity;
            if (_postButton != null)
                _postButton.Enabled = entity?.Status == "Draft";
            if (_voidButton != null)
                _voidButton.Enabled = entity != null && entity.Status != "Voided";
            // Only Draft vouchers can be edited or deleted (rules below);
            // reflect that on the buttons instead of erroring after a tap.
            if (entity != null && entity.Status != "Draft")
            {
                if (_editButton != null) _editButton.Enabled = false;
                if (_deleteButton != null) _deleteButton.Enabled = false;
            }
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("VoucherNo", "Voucher #", 150),
                CommercialListUi.TextColumn("VoucherDate", "Date", 130),
                CommercialListUi.TextColumn("ReferenceNo", "Reference", 140),
                CommercialListUi.TextColumn("Description", "Description", 280),
                CommercialListUi.MoneyColumn("TotalDebit", "Debit", 150),
                CommercialListUi.MoneyColumn("TotalCredit", "Credit", 150),
                CommercialListUi.MoneyColumn("Difference", "Difference", 140),
                CommercialListUi.TextColumn("BalanceCheck", "Balance", 150),
                CommercialListUi.TextColumn("Status", "Status", 130)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || _grid.Rows[e.RowIndex].DataBoundItem is not JournalVoucher voucher) return;
            var column = _grid.Columns[e.ColumnIndex].DataPropertyName;
            var difference = voucher.TotalDebit - voucher.TotalCredit;
            var balanced = Math.Abs(difference) <= BalanceTolerance;

            switch (column)
            {
                case "VoucherNo":
                    e.Value = string.IsNullOrWhiteSpace(voucher.VoucherNo) ? $"#{voucher.Id}" : voucher.VoucherNo;
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                        e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                    break;
                case "VoucherDate":
                    // Voucher dates are picked as shop-local calendar
                    // dates in the edit form, so show them as stored.
                    e.Value = voucher.VoucherDate.ToString("yyyy-MM-dd");
                    e.FormattingApplied = true;
                    break;
                case "ReferenceNo":
                case "Description":
                    if (string.IsNullOrWhiteSpace(e.Value as string))
                    {
                        e.Value = "—";
                        e.FormattingApplied = true;
                    }
                    break;
                case "Difference":
                    e.Value = difference.ToString("#,##0");
                    e.FormattingApplied = true;
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                        if (!balanced)
                        {
                            e.CellStyle.ForeColor = BrandTheme.DangerText;
                            e.CellStyle.Font = new Font(BrandTheme.FontFamily, 11F, FontStyle.Bold);
                        }
                    }
                    break;
                case "BalanceCheck":
                    e.Value = FormLocalizer.Translate(balanced ? "Balanced" : "Not Balanced");
                    e.FormattingApplied = true;
                    if (balanced)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                    else
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Danger, BrandTheme.DangerText);
                    break;
                case "Status":
                    e.Value = FormLocalizer.Translate(voucher.Status ?? string.Empty);
                    e.FormattingApplied = true;
                    if (voucher.Status == "Posted")
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Primary, BrandTheme.PrimaryText);
                    else
                        CommercialListUi.StatusBadge(e.CellStyle, voucher.Status);
                    break;
            }
        }

        protected override async Task<IEnumerable<JournalVoucher>> GetItemsAsync(CancellationToken cancellationToken)
        {
            var all = await _service.GetAllAsync(cancellationToken);
            UpdateKpis(all);

            IEnumerable<JournalVoucher> filtered = all;
            var today = DateTime.Today;
            filtered = _periodFilter.Text switch
            {
                "Today" => filtered.Where(v => v.VoucherDate.Date == today),
                "This Week" => filtered.Where(v => v.VoucherDate.Date >= today.AddDays(-6)),
                "This Month" => filtered.Where(v =>
                    v.VoucherDate.Year == today.Year && v.VoucherDate.Month == today.Month),
                _ => filtered
            };

            return filtered
                .OrderByDescending(v => v.VoucherDate)
                .ThenByDescending(v => v.Id)
                .ToList();
        }

        private void UpdateKpis(IReadOnlyList<JournalVoucher> all)
        {
            if (_kpiValues.Length < 4) return;
            // Voided vouchers are cancelled entries and stay out of the
            // debit / credit totals; drafts are included so the totals
            // match the work visible in the grid.
            var active = all.Where(v => v.Status != "Voided").ToList();
            _kpiValues[0].Text = CommercialListUi.Money(active.Sum(v => v.TotalDebit));
            _kpiValues[1].Text = CommercialListUi.Money(active.Sum(v => v.TotalCredit));
            _kpiValues[2].Text = CommercialListUi.Count(all.Count(v => v.Status == "Draft"));
            _kpiValues[3].Text = CommercialListUi.Count(active.Count(
                v => Math.Abs(v.TotalDebit - v.TotalCredit) > BalanceTolerance));
        }

        protected override IQueryable<JournalVoucher> ApplyStatusFilter(IQueryable<JournalVoucher> query, string status)
        {
            if (string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
                return query;

            return query.Where(v => v.Status == status);
        }

        protected override IQueryable<JournalVoucher> ApplyDateFromFilter(IQueryable<JournalVoucher> query, DateTime dateFrom) =>
            query.Where(v => v.VoucherDate >= dateFrom);

        protected override IQueryable<JournalVoucher> ApplyDateToFilter(IQueryable<JournalVoucher> query, DateTime dateTo) =>
            query.Where(v => v.VoucherDate <= dateTo);

        private void PostSelected_Click(object? sender, EventArgs e) => _ = PostSelectedAsync();
        private void VoidSelected_Click(object? sender, EventArgs e) => _ = VoidSelectedAsync();

        private async Task PostSelectedAsync()
        {
            var entity = SelectedEntity;
            if (entity == null) return;

            if (entity.Status != "Draft")
            {
                ShowError("Only Draft vouchers can be posted.");
                return;
            }
            if (!ShowConfirm("Post this journal voucher?")) return;

            try
            {
                await _service.PostAsync(entity.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Post failed: {ex.Message}");
            }
        }

        private async Task VoidSelectedAsync()
        {
            var entity = SelectedEntity;
            if (entity == null) return;

            if (entity.Status == "Voided")
            {
                ShowError("Voucher is already voided.");
                return;
            }
            if (!ShowConfirm("Void this journal voucher?")) return;

            try
            {
                await _service.VoidAsync(entity.Id);
                await LoadAsync();
            }
            catch (Exception ex)
            {
                ShowError($"Void failed: {ex.Message}");
            }
        }

        protected override async Task OnNewAsync()
        {
            var voucher = new JournalVoucher
            {
                VoucherDate = DateTime.Today,
                Details = new List<JournalVoucherDetail>()
            };

            using var dialog = _serviceProvider.GetRequiredService<JournalVoucherEditForm>();
            dialog.LoadEntityData(voucher);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(voucher);
                await _service.AddAsync(voucher);
                await LoadAsync();
            }
        }

        protected override async Task OnEditAsync(JournalVoucher entity)
        {
            if (entity.Status != "Draft")
            {
                ShowError("Only Draft vouchers can be edited.");
                return;
            }

            var voucher = await _service.GetByIdWithDetailsAsync(entity.Id);
            if (voucher == null)
            {
                ShowError("Voucher not found.");
                return;
            }

            using var dialog = _serviceProvider.GetRequiredService<JournalVoucherEditForm>();
            dialog.LoadEntityData(voucher);
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                dialog.SaveEntityData(voucher);
                await _service.UpdateAsync(voucher);
                await LoadAsync();
            }
        }

        protected override async Task OnDeleteAsync()
        {
            var entity = SelectedEntity;
            if (entity == null) return;

            if (entity.Status != "Draft")
            {
                ShowError("Only Draft vouchers can be deleted.");
                return;
            }

            await base.OnDeleteAsync();
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            var voucher = await _service.GetByIdAsync(id, cancellationToken);
            if (voucher == null || voucher.Status != "Draft") return;

            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
