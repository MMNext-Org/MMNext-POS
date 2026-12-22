using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>Paper a voucher/slip/invoice template prints on.</summary>
    public enum VoucherPaper
    {
        A4,
        A5,
        /// <summary>80 mm thermal roll; height grows with content, one page.</summary>
        Thermal80
    }

    /// <summary>
    /// Declarative voucher/slip/invoice layout (see REPORTS-MIGRATION.md):
    /// company header, title, meta lines (voucher no/date/party), a line
    /// table, a totals block and optional signature lines. The A4/A5
    /// voucher, thermal slip and invoice/receipt XtraReports all share
    /// this shape, so each report is now a template value plus its query.
    /// Rendering reuses <see cref="TableReportDocument"/> with the paper's
    /// page setup and a font size that fits the paper width, so Myanmar
    /// text goes through the same Pyidaungsu GDI+ path as summary tables.
    /// </summary>
    public sealed record VoucherTemplate(
        string Title,
        IReadOnlyList<TableColumn> Columns,
        VoucherPaper Paper = VoucherPaper.A4,
        bool ShowSignatures = false)
    {
        public float FontSizePt => Paper switch
        {
            VoucherPaper.Thermal80 => 7.5f,
            VoucherPaper.A5 => 8.5f,
            _ => 9f
        };

        /// <summary>Page setup for fixed-size paper. Thermal height is
        /// content-sized by <see cref="VoucherReportDocument"/> instead.</summary>
        public ReportPageSetup FixedPageSetup => Paper switch
        {
            VoucherPaper.A5 => ReportPageSetup.A5(10f),
            VoucherPaper.Thermal80 => new ReportPageSetup(80f, 297f, 4f),
            _ => ReportPageSetup.A4(12f)
        };

        internal TableTemplate ToTableTemplate(ReportPageSetup pageSetup) =>
            new(Title, Columns, CustomPageSetup: pageSetup, FontSizePt: FontSizePt);
    }

    /// <summary>
    /// Printable voucher document. A4/A5 paginate like a summary table;
    /// thermal slips get a single page whose height is sized to the
    /// content (continuous roll), so the printer driver is told the real
    /// slip length instead of a fixed sheet.
    /// </summary>
    public sealed class VoucherReportDocument : IReportDocument
    {
        private readonly TableReportDocument _inner;

        public VoucherReportDocument(
            VoucherTemplate template,
            IReadOnlyList<string> metaLines,
            IReadOnlyList<TableRow> rows,
            IReadOnlyList<string>? totalsLines = null)
        {
            ArgumentNullException.ThrowIfNull(template);
            ArgumentNullException.ThrowIfNull(metaLines);
            ArgumentNullException.ThrowIfNull(rows);
            Template = template;
            MetaLines = metaLines;
            Rows = rows;
            TotalsLines = totalsLines ?? Array.Empty<string>();

            var summary = new List<string>(TotalsLines);
            if (template.ShowSignatures)
            {
                summary.Add(string.Empty);
                summary.Add("Prepared by: ________________    Approved by: ________________");
            }

            var setup = template.FixedPageSetup;
            if (template.Paper == VoucherPaper.Thermal80)
            {
                setup = setup with { PaperHeightMm = EstimateThermalHeightMm(metaLines.Count, rows, summary.Count) };
            }

            _inner = new TableReportDocument(
                template.ToTableTemplate(setup), metaLines, rows, null, summary);
        }

        public VoucherTemplate Template { get; }

        public IReadOnlyList<string> MetaLines { get; }

        public IReadOnlyList<TableRow> Rows { get; }

        public IReadOnlyList<string> TotalsLines { get; }

        public string Title => _inner.Title;

        public ReportPageSetup PageSetup => _inner.PageSetup;

        public int PageCount => _inner.PageCount;

        public void DrawPage(Graphics graphics, int pageIndex) =>
            _inner.DrawPage(graphics, pageIndex);

        /// <summary>CSV export of meta lines, line table and totals.</summary>
        public byte[] ToCsvBytes() => _inner.ToCsvBytes();

        /// <summary>PDF export (rendered pages, Myanmar text preserved).</summary>
        public byte[] ToPdfBytes(int dpi = 200) => ReportPdf.ToPdfBytes(this, dpi);

        /// <summary>
        /// Generous content-height estimate for a thermal slip at 7.5 pt:
        /// header/title block, meta lines, header row, wrapped line rows
        /// (long cell text counted by length), totals/signature lines and
        /// margins/footer. Over-estimating only feeds a little extra
        /// paper; under-estimating would paginate onto a second slip.
        /// </summary>
        internal static float EstimateThermalHeightMm(
            int metaLineCount, IReadOnlyList<TableRow> rows, int summaryLineCount)
        {
            float height = 8f // top+bottom margin
                + 14f // company header
                + 8f // title
                + (metaLineCount * 5f)
                + 7f // table header row
                + (summaryLineCount * 5.5f)
                + 8f; // footer + tear-off slack

            foreach (var row in rows)
            {
                int longest = row.Cells.Where(c => c != null).Select(c => c!.Length).DefaultIfEmpty(0).Max();
                // ~28 chars fit a wide cell at 7.5 pt on 72 mm printable.
                int wrappedLines = Math.Max(1, (int)Math.Ceiling(longest / 28f));
                height += Math.Max(5.5f, wrappedLines * 4.2f);
            }

            return Math.Clamp(height, 80f, 1200f);
        }
    }
}
