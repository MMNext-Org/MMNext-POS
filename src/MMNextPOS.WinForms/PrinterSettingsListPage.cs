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
    /// Commercial POS printers page: KPI header (printers, defaults,
    /// receipt printers, cash-drawer printers), document-type filter and
    /// default / drawer / auto-cut / status badges. Inactive
    /// configurations stay listed (status filter) so they can be
    /// reactivated instead of disappearing from the page.
    /// </summary>
    public partial class PrinterSettingsListPage : ListPage<PrinterSetting, IPrinterSettingService>
    {
        private NativeComboBoxEdit _documentCombo = null!;
        private NativeComboBoxEdit _statusCombo = null!;
        private NativeLabel[] _kpiValues = Array.Empty<NativeLabel>();
        private bool _suppressFilterEvents;
        private bool _busy;
        private Font? _boldCellFont;
        private string? _boldCellFontFamily;

        // CellFormatting fires per cell per paint: allocating a Font
        // there leaks GDI handles. Cache one, keyed by family so a
        // language/font switch still picks the new family up.
        private Font BoldCellFont
        {
            get
            {
                if (_boldCellFont == null || _boldCellFontFamily != BrandTheme.FontFamily)
                {
                    _boldCellFont?.Dispose();
                    _boldCellFontFamily = BrandTheme.FontFamily;
                    _boldCellFont = new Font(_boldCellFontFamily, BrandTheme.BodySize, FontStyle.Bold);
                }
                return _boldCellFont;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
                _boldCellFont?.Dispose();
            base.Dispose(disposing);
        }

        public PrinterSettingsListPage(IPrinterSettingService service, IServiceProvider serviceProvider)
            : base(service, serviceProvider)
        {
        }

        protected override string GetPageTitle() => "Printers";

        protected override void InitializeComponent()
        {
            base.InitializeComponent();
            var bar = CommercialListUi.AttachFilterBar(_toolbar);
            _documentCombo = CommercialListUi.AddFilterCombo(bar, "Document", 200,
                "All", "Receipt", "Invoice", "Voucher", "Label", "Report");
            _documentCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _statusCombo = CommercialListUi.AddFilterCombo(bar, "Status", 170,
                "All", "Active", "Inactive");
            _statusCombo.EditValueChanged += (s, e) => { if (!_suppressFilterEvents) _ = LoadAsync(); };
            _kpiValues = CommercialListUi.AttachKpiStrip(_toolbar,
                ("Printers", BrandTheme.Primary),
                ("Default Printers", BrandTheme.Accent),
                ("Receipt Printers", BrandTheme.Warning),
                ("Cash Drawer", BrandTheme.Danger));
            _searchBox.Properties.NullValuePrompt = "🔍 Code / Printer Name...";
            _grid.CellFormatting += Grid_CellFormatting;
        }

        protected override void ClearFilters()
        {
            _suppressFilterEvents = true;
            try
            {
                _documentCombo.SelectedIndex = 0;
                _statusCombo.SelectedIndex = 0;
            }
            finally { _suppressFilterEvents = false; }
            base.ClearFilters();
        }

        protected override void ConfigureColumns(DataGridView view)
        {
            view.Columns.Clear();
            view.Columns.AddRange(new DataGridViewColumn[]
            {
                CommercialListUi.TextColumn("Code", "Code", 140),
                CommercialListUi.TextColumn("Name", "Printer Name", 190),
                CommercialListUi.TextColumn("PrinterName", "Printer", 200),
                CommercialListUi.TextColumn("DocumentType", "Document", 115),
                CommercialListUi.TextColumn("PaperSize", "Paper", 85),
                CommercialListUi.TextColumn("PaperWidthMm", "Width (mm)", 95),
                CommercialListUi.TextColumn("CharactersPerLine", "Chars/Line", 95),
                CommercialListUi.TextColumn("Copies", "Copies", 75),
                CommercialListUi.TextColumn("OpenCashDrawer", "Drawer", 85),
                CommercialListUi.TextColumn("AutoCut", "Auto Cut", 90),
                CommercialListUi.TextColumn("IsDefault", "Default", 110),
                CommercialListUi.TextColumn("IsActive", "Status", 110)
            });
        }

        private void Grid_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= _grid.Rows.Count ||
                e.ColumnIndex < 0 || e.ColumnIndex >= _grid.Columns.Count ||
                _grid.Rows[e.RowIndex].DataBoundItem is not PrinterSetting printer) return;
            switch (_grid.Columns[e.ColumnIndex].DataPropertyName)
            {
                case "Code":
                    if (e.CellStyle != null)
                    {
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                        e.CellStyle.Font = BoldCellFont;
                    }
                    break;
                case "Name":
                    if (e.CellStyle != null)
                        e.CellStyle.Font = BoldCellFont;
                    break;
                case "DocumentType":
                    e.Value = FormLocalizer.Translate(printer.DocumentType ?? string.Empty);
                    e.FormattingApplied = true;
                    CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.Text);
                    break;
                case "PaperSize":
                case "PaperWidthMm":
                case "CharactersPerLine":
                case "Copies":
                    if (e.CellStyle != null)
                        e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    break;
                case "OpenCashDrawer":
                    YesNoBadge(e, printer.OpenCashDrawer);
                    break;
                case "AutoCut":
                    YesNoBadge(e, printer.AutoCut);
                    break;
                case "IsDefault":
                    e.Value = printer.IsDefault
                        ? "★ " + FormLocalizer.Translate("Default")
                        : "—";
                    e.FormattingApplied = true;
                    if (printer.IsDefault)
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.Accent, BrandTheme.PrimaryText);
                    else
                        CommercialListUi.Badge(e.CellStyle, BrandTheme.CreamAlt, BrandTheme.MutedText);
                    break;
                case "IsActive":
                    e.Value = FormLocalizer.Translate(printer.IsActive ? "Active" : "Inactive");
                    e.FormattingApplied = true;
                    CommercialListUi.StatusBadge(e.CellStyle, printer.IsActive ? "Active" : "Inactive");
                    break;
            }
        }

        private static void YesNoBadge(DataGridViewCellFormattingEventArgs e, bool value)
        {
            e.Value = FormLocalizer.Translate(value ? "Yes" : "No");
            e.FormattingApplied = true;
            CommercialListUi.Badge(e.CellStyle,
                value ? BrandTheme.Primary : BrandTheme.CreamAlt,
                value ? BrandTheme.PrimaryDark : BrandTheme.MutedText);
        }

        protected override async Task<IEnumerable<PrinterSetting>> GetItemsAsync(CancellationToken cancellationToken)
        {
            // All configurations, not active-only: an inactive printer
            // must remain visible so it can be edited/reactivated.
            var all = ((await _service.GetAllAsync(cancellationToken))
                ?? Enumerable.Empty<PrinterSetting>())
                .Where(p => !p.IsDeleted)
                .ToList();

            if (_kpiValues.Length >= 4)
            {
                _kpiValues[0].Text = CommercialListUi.Count(all.Count);
                _kpiValues[1].Text = CommercialListUi.Count(all.Count(p => p.IsDefault));
                _kpiValues[2].Text = CommercialListUi.Count(all.Count(p =>
                    string.Equals(p.DocumentType, "Receipt", StringComparison.OrdinalIgnoreCase)));
                _kpiValues[3].Text = CommercialListUi.Count(all.Count(p => p.OpenCashDrawer));
            }

            // SelectedIndex, not Text: filter logic must not depend on
            // the (localized) display text of the combos.
            IEnumerable<PrinterSetting> filtered = all;
            if (_documentCombo.SelectedIndex > 0)
            {
                var documentType = _documentCombo.SelectedItem?.ToString();
                filtered = filtered.Where(p => string.Equals(
                    p.DocumentType, documentType, StringComparison.OrdinalIgnoreCase));
            }
            if (_statusCombo.SelectedIndex == 1) filtered = filtered.Where(p => p.IsActive);
            else if (_statusCombo.SelectedIndex == 2) filtered = filtered.Where(p => !p.IsActive);
            return filtered.ToList();
        }

        protected override async Task OnNewAsync()
        {
            // Toolbar stays enabled during the save: a second click
            // would open a second dialog and can insert a duplicate.
            if (_busy) return;
            _busy = true;
            try
            {
                using var dialog = _serviceProvider.GetRequiredService<PrinterSettingEditForm>();
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    var entity = new PrinterSetting();
                    dialog.SaveEntityData(entity);
                    await _service.AddAsync(entity, CancellationToken);
                    if (entity.IsDefault &&
                        !await _service.SetDefaultAsync(entity.Id, CancellationToken))
                        throw new InvalidOperationException(
                            "Printer saved, but it could not be set as the default printer.");
                    await LoadAsync();
                }
            }
            finally { _busy = false; }
        }

        protected override async Task OnEditAsync(PrinterSetting entity)
        {
            if (_busy) return;
            _busy = true;
            try
            {
                using var dialog = _serviceProvider.GetRequiredService<PrinterSettingEditForm>();
                dialog.LoadEntityData(entity);
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    var wasDefault = entity.IsDefault;
                    var wasDocumentType = entity.DocumentType;
                    dialog.SaveEntityData(entity);
                    await _service.UpdateAsync(entity, CancellationToken);
                    // Re-assert the default when it was just switched on
                    // or the document type changed (the old type may
                    // still hold another default for the new type).
                    if (entity.IsDefault &&
                        (!wasDefault ||
                         !string.Equals(wasDocumentType, entity.DocumentType,
                             StringComparison.OrdinalIgnoreCase)) &&
                        !await _service.SetDefaultAsync(entity.Id, CancellationToken))
                        throw new InvalidOperationException(
                            "Printer saved, but it could not be set as the default printer.");
                    await LoadAsync();
                }
            }
            finally { _busy = false; }
        }

        protected override async Task DeleteAsync(int id, CancellationToken cancellationToken)
        {
            await _service.DeleteAsync(id, cancellationToken);
        }
    }
}
