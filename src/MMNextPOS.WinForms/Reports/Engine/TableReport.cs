using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>Horizontal alignment of a table column's cells.</summary>
    public enum ReportTextAlign
    {
        Left,
        Center,
        Right
    }

    /// <summary>Visual style of one table row.</summary>
    public enum TableRowStyle
    {
        Normal,
        /// <summary>Section heading spanning the table (bold, shaded).</summary>
        Section,
        /// <summary>Subtotal row (bold, light shading).</summary>
        Subtotal,
        /// <summary>Grand-total row (bold, stronger shading, top rule).</summary>
        Total
    }

    /// <summary>
    /// One column of a <see cref="TableTemplate"/>. Width is a relative
    /// weight: the printable width is split in proportion to the weights,
    /// so templates never deal in absolute positions.
    /// </summary>
    public sealed record TableColumn(
        string Header,
        float WidthWeight = 1f,
        ReportTextAlign Alignment = ReportTextAlign.Left);

    /// <summary>One data row: pre-formatted cell text plus its style.</summary>
    public sealed record TableRow(IReadOnlyList<string?> Cells, TableRowStyle Style = TableRowStyle.Normal);

    /// <summary>
    /// Declarative summary-table layout (see REPORTS-MIGRATION.md). The ~93
    /// XtraReport summary reports all share this shape — company header,
    /// title, parameter lines, a column table with a repeating header row,
    /// an optional totals row and footer summary lines — so each report is
    /// now a template value plus its query, instead of ~200 lines of band
    /// and XRTable construction.
    /// </summary>
    public sealed record TableTemplate(
        string Title,
        IReadOnlyList<TableColumn> Columns,
        bool Landscape = false,
        ReportPageSetup? CustomPageSetup = null,
        float FontSizePt = 9f)
    {
        /// <summary>Page setup; landscape suits wide (7+ column) tables.
        /// Voucher templates supply A5/thermal setups via CustomPageSetup.</summary>
        public ReportPageSetup PageSetup => CustomPageSetup ?? (Landscape
            ? ReportPageSetup.A4Landscape(10f)
            : ReportPageSetup.A4(12f));
    }

    /// <summary>
    /// Paginated A4 summary table rendered from a <see cref="TableTemplate"/>
    /// and pre-formatted row data. The header row repeats on every page,
    /// long cell text wraps (growing the row), the totals row and summary
    /// lines follow the last data row, and every page carries a
    /// "Page x of y" footer. The same row data exports to CSV, which
    /// replaces the old ExportToPdf/ExportToXlsx byte contract for summary
    /// reports (PDF remains available via the print dialog's
    /// "Microsoft Print to PDF" printer).
    /// </summary>
    public sealed class TableReportDocument : IReportDocument
    {
        private float CompanyHeaderHeightMm => 16f * Scale;
        private float TitleHeightMm => 9f * Scale;
        private float ParameterLineHeightMm => 5.5f * Scale;
        private float HeaderRowHeightMm => 8f * Scale;
        private float MinRowHeightMm => 6.5f * Scale;
        private float SummaryLineHeightMm => 6f * Scale;
        private float FooterHeightMm => 8f * Scale;
        private float CellPaddingMm => 1.2f * Scale;

        private float Scale => Math.Clamp(_template.FontSizePt, 6f, 12f) / 9f;

        private static readonly Color BrandBlue = Color.FromArgb(0, 122, 204);
        private static readonly Color HeaderBackColor = BrandBlue;
        private static readonly Color SectionBackColor = Color.FromArgb(220, 235, 247);
        private static readonly Color SubtotalBackColor = Color.FromArgb(240, 240, 240);
        private static readonly Color TotalBackColor = Color.FromArgb(225, 225, 225);
        private static readonly Color GridColor = Color.LightGray;

        private readonly TableTemplate _template;
        private readonly IReadOnlyList<string> _parameterLines;
        private readonly IReadOnlyList<TableRow> _rows;
        private readonly IReadOnlyList<string?>? _totalsRow;
        private readonly IReadOnlyList<string> _summaryLines;
        private readonly DateTime _printedAt;
        private readonly float[] _columnWidthsMm;
        private readonly List<int> _pageStartRows;

        public TableReportDocument(
            TableTemplate template,
            IReadOnlyList<string> parameterLines,
            IReadOnlyList<TableRow> rows,
            IReadOnlyList<string?>? totalsRow = null,
            IReadOnlyList<string>? summaryLines = null)
            : this(template, parameterLines, rows, totalsRow, summaryLines, DateTime.Now)
        {
        }

        internal TableReportDocument(
            TableTemplate template,
            IReadOnlyList<string> parameterLines,
            IReadOnlyList<TableRow> rows,
            IReadOnlyList<string?>? totalsRow,
            IReadOnlyList<string>? summaryLines,
            DateTime printedAt)
        {
            _template = template ?? throw new ArgumentNullException(nameof(template));
            if (template.Columns.Count == 0)
            {
                throw new ArgumentException("A table template needs at least one column.", nameof(template));
            }

            _parameterLines = parameterLines ?? throw new ArgumentNullException(nameof(parameterLines));
            _rows = rows ?? throw new ArgumentNullException(nameof(rows));
            _totalsRow = totalsRow;
            _summaryLines = summaryLines ?? Array.Empty<string>();
            _printedAt = printedAt;
            PageSetup = template.PageSetup;

            float totalWeight = template.Columns.Sum(c => Math.Max(0.1f, c.WidthWeight));
            _columnWidthsMm = template.Columns
                .Select(c => PageSetup.ContentWidthMm * Math.Max(0.1f, c.WidthWeight) / totalWeight)
                .ToArray();

            _pageStartRows = Paginate();
        }

        public string Title => _template.Title;

        public ReportPageSetup PageSetup { get; }

        public int PageCount => _pageStartRows.Count;

        /// <summary>Data rows on the given page (totals/summary excluded).</summary>
        public int RowsOnPage(int pageIndex)
        {
            int start = _pageStartRows[pageIndex];
            int end = pageIndex + 1 < _pageStartRows.Count ? _pageStartRows[pageIndex + 1] : _rows.Count;
            return end - start;
        }

        /// <summary>
        /// CSV export of the table (title, parameter lines, header, rows,
        /// totals, summary lines) with a UTF-8 BOM so Excel opens Myanmar
        /// text correctly.
        /// </summary>
        public byte[] ToCsvBytes()
        {
            var sb = new StringBuilder();
            sb.AppendLine(CsvEscape(_template.Title));
            foreach (string line in _parameterLines)
            {
                sb.AppendLine(CsvEscape(line));
            }

            sb.AppendLine(string.Join(",", _template.Columns.Select(c => CsvEscape(c.Header))));
            foreach (var row in _rows)
            {
                sb.AppendLine(string.Join(",", PadCells(row.Cells).Select(CsvEscape)));
            }

            if (_totalsRow != null)
            {
                sb.AppendLine(string.Join(",", PadCells(_totalsRow).Select(CsvEscape)));
            }

            foreach (string line in _summaryLines)
            {
                sb.AppendLine(CsvEscape(line));
            }

            byte[] bom = { 0xEF, 0xBB, 0xBF };
            return bom.Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        }

        public void DrawPage(Graphics graphics, int pageIndex)
        {
            ArgumentNullException.ThrowIfNull(graphics);
            if (pageIndex < 0 || pageIndex >= PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex));
            }

            float left = PageSetup.MarginMm;
            float width = PageSetup.ContentWidthMm;
            float y = PageSetup.MarginMm;

            if (pageIndex == 0)
            {
                y = DrawCompanyHeader(graphics, left, y, width);
                y = DrawTitleBlock(graphics, left, y, width);
            }

            y = DrawHeaderRow(graphics, left, y);

            int start = _pageStartRows[pageIndex];
            int end = pageIndex + 1 < _pageStartRows.Count ? _pageStartRows[pageIndex + 1] : _rows.Count;
            for (int i = start; i < end; i++)
            {
                y += DrawRow(graphics, _rows[i], left, y);
            }

            if (pageIndex == PageCount - 1)
            {
                if (_totalsRow != null)
                {
                    y += DrawRow(graphics, new TableRow(_totalsRow, TableRowStyle.Total), left, y);
                }

                y = DrawSummaryLines(graphics, left, y + 3f, width);
            }

            DrawPageFooter(graphics, left, width, pageIndex);
        }

        // ---- pagination -------------------------------------------------

        private float FirstPageHeaderHeightMm =>
            CompanyHeaderHeightMm + TitleHeightMm
            + (_parameterLines.Count * ParameterLineHeightMm)
            + HeaderRowHeightMm;

        private float BodyBottomMm => PageSetup.PaperHeightMm - PageSetup.MarginMm - FooterHeightMm;

        private List<int> Paginate()
        {
            var starts = new List<int> { 0 };
            float y = PageSetup.MarginMm + FirstPageHeaderHeightMm;

            for (int i = 0; i < _rows.Count; i++)
            {
                float rowHeight = MeasureRowHeightMm(_rows[i]);
                if (y + rowHeight > BodyBottomMm && i > starts[^1])
                {
                    starts.Add(i);
                    y = PageSetup.MarginMm + HeaderRowHeightMm;
                }

                y += rowHeight;
            }

            // Keep the totals row + summary lines with the last page; if
            // they no longer fit, spill them onto a final page of their own
            // (header row still repeats there).
            float tailHeight = (_totalsRow != null ? MeasureRowHeightMm(new TableRow(_totalsRow, TableRowStyle.Total)) : 0f)
                + 3f + (_summaryLines.Count * SummaryLineHeightMm);
            if ((_totalsRow != null || _summaryLines.Count > 0)
                && y + tailHeight > BodyBottomMm
                && _rows.Count > starts[^1])
            {
                starts.Add(_rows.Count);
            }

            return starts;
        }

        /// <summary>
        /// Row height from wrapped cell text. Measuring needs a graphics
        /// surface; a 1x1 bitmap at 96 dpi is enough because heights are
        /// computed in millimetres, independent of the output device.
        /// </summary>
        private float MeasureRowHeightMm(TableRow row)
        {
            using var bitmap = new Bitmap(1, 1);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.PageUnit = GraphicsUnit.Millimeter;
            using var font = RowFont(row.Style);
            return MeasureRowHeightMm(graphics, row, font);
        }

        private float MeasureRowHeightMm(Graphics graphics, TableRow row, Font font)
        {
            var cells = PadCells(row.Cells);
            float maxTextHeight = 0f;
            for (int c = 0; c < cells.Count; c++)
            {
                if (string.IsNullOrEmpty(cells[c]))
                {
                    continue;
                }

                var size = graphics.MeasureString(
                    cells[c], font, (int)Math.Max(4f, _columnWidthsMm[c] - (CellPaddingMm * 2f)));
                maxTextHeight = Math.Max(maxTextHeight, size.Height);
            }

            return Math.Max(MinRowHeightMm, maxTextHeight + 1.6f);
        }

        // ---- drawing ----------------------------------------------------

        private float DrawCompanyHeader(Graphics graphics, float left, float y, float width)
        {
            using var nameFont = new Font(BrandTheme.FontFamily, 16f * Scale, FontStyle.Bold);
            using var detailFont = new Font(BrandTheme.FontFamily, 8.5f * Scale);
            using var brandBrush = new SolidBrush(BrandBlue);
            using var grayBrush = new SolidBrush(Color.Gray);

            graphics.DrawString("MMNext POS", nameFont, brandBrush, left, y);
            graphics.DrawString("Modern Point of Sale System", detailFont, grayBrush, left, y + (8f * Scale));

            string printed = $"Printed: {_printedAt:yyyy-MM-dd HH:mm:ss}";
            var printedSize = graphics.MeasureString(printed, detailFont);
            graphics.DrawString(printed, detailFont, grayBrush, left + width - printedSize.Width, y + (8f * Scale));

            return y + CompanyHeaderHeightMm;
        }

        private float DrawTitleBlock(Graphics graphics, float left, float y, float width)
        {
            using var titleFont = new Font(BrandTheme.FontFamily, 14f * Scale, FontStyle.Bold);
            using var paramFont = FontHelper.CreateMyanmarFont(9.5f * Scale);
            using var titleBrush = new SolidBrush(Color.FromArgb(51, 51, 51));
            using var paramBrush = new SolidBrush(Color.Black);
            using var centerFormat = new StringFormat { Alignment = StringAlignment.Center };

            graphics.DrawString(_template.Title, titleFont, titleBrush,
                new RectangleF(left, y, width, TitleHeightMm), centerFormat);
            y += TitleHeightMm;

            foreach (string line in _parameterLines)
            {
                graphics.DrawString(line, paramFont, paramBrush, left, y);
                y += ParameterLineHeightMm;
            }

            using var rulePen = new Pen(Color.Black, 0.35f);
            graphics.DrawLine(rulePen, left, y + 0.8f, left + width, y + 0.8f);
            return y + 1.6f;
        }

        private float DrawHeaderRow(Graphics graphics, float left, float y)
        {
            using var font = new Font(BrandTheme.FontFamily, 9f * Scale, FontStyle.Bold);
            using var backBrush = new SolidBrush(HeaderBackColor);
            using var textBrush = new SolidBrush(Color.White);
            using var gridPen = new Pen(Color.White, 0.2f);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center,
                Trimming = StringTrimming.EllipsisCharacter
            };

            float x = left;
            for (int c = 0; c < _template.Columns.Count; c++)
            {
                var rect = new RectangleF(x, y, _columnWidthsMm[c], HeaderRowHeightMm);
                graphics.FillRectangle(backBrush, rect);
                graphics.DrawRectangle(gridPen, rect.X, rect.Y, rect.Width, rect.Height);
                graphics.DrawString(_template.Columns[c].Header, font, textBrush,
                    RectangleF.Inflate(rect, -CellPaddingMm, 0f), format);
                x += _columnWidthsMm[c];
            }

            return y + HeaderRowHeightMm;
        }

        private float DrawRow(Graphics graphics, TableRow row, float left, float y)
        {
            using var font = RowFont(row.Style);
            float height = MeasureRowHeightMm(graphics, row, font);
            var cells = PadCells(row.Cells);

            Color? backColor = row.Style switch
            {
                TableRowStyle.Section => SectionBackColor,
                TableRowStyle.Subtotal => SubtotalBackColor,
                TableRowStyle.Total => TotalBackColor,
                _ => null
            };

            using var textBrush = new SolidBrush(Color.Black);
            using var gridPen = new Pen(GridColor, 0.2f);
            if (backColor.HasValue)
            {
                using var backBrush = new SolidBrush(backColor.Value);
                graphics.FillRectangle(backBrush, left, y, PageSetup.ContentWidthMm, height);
            }

            float x = left;
            for (int c = 0; c < cells.Count; c++)
            {
                var rect = new RectangleF(x, y, _columnWidthsMm[c], height);
                graphics.DrawRectangle(gridPen, rect.X, rect.Y, rect.Width, rect.Height);
                if (!string.IsNullOrEmpty(cells[c]))
                {
                    using var format = new StringFormat
                    {
                        Alignment = _template.Columns[c].Alignment switch
                        {
                            ReportTextAlign.Center => StringAlignment.Center,
                            ReportTextAlign.Right => StringAlignment.Far,
                            _ => StringAlignment.Near
                        },
                        LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisCharacter
                    };
                    graphics.DrawString(cells[c], font, textBrush,
                        RectangleF.Inflate(rect, -CellPaddingMm, -0.4f), format);
                }

                x += _columnWidthsMm[c];
            }

            return height;
        }

        private float DrawSummaryLines(Graphics graphics, float left, float y, float width)
        {
            if (_summaryLines.Count == 0)
            {
                return y;
            }

            using var rulePen = new Pen(Color.Black, 0.35f);
            graphics.DrawLine(rulePen, left, y, left + width, y);
            y += 2f;

            using var font = FontHelper.CreateMyanmarFontBold(9.5f * Scale);
            using var brush = new SolidBrush(Color.Black);
            foreach (string line in _summaryLines)
            {
                graphics.DrawString(line, font, brush, left, y);
                y += SummaryLineHeightMm;
            }

            return y;
        }

        private void DrawPageFooter(Graphics graphics, float left, float width, int pageIndex)
        {
            using var font = new Font(BrandTheme.FontFamily, 8f * Scale);
            using var brush = new SolidBrush(Color.Gray);
            using var centerFormat = new StringFormat { Alignment = StringAlignment.Center };
            float y = PageSetup.PaperHeightMm - PageSetup.MarginMm - FooterHeightMm + 2f;
            graphics.DrawString(
                $"{_template.Title}  —  Page {pageIndex + 1} of {PageCount}",
                font, brush, new RectangleF(left, y, width, FooterHeightMm), centerFormat);
        }

        private Font RowFont(TableRowStyle style) => style == TableRowStyle.Normal
            ? FontHelper.CreateMyanmarFont(_template.FontSizePt)
            : FontHelper.CreateMyanmarFontBold(_template.FontSizePt);

        private IReadOnlyList<string> PadCells(IReadOnlyList<string?> cells)
        {

            var padded = new string[_template.Columns.Count];
            for (int i = 0; i < padded.Length; i++)
            {
                padded[i] = i < cells.Count ? cells[i] ?? string.Empty : string.Empty;
            }

            return padded;
        }

        private static string CsvEscape(string? value)
        {
            value ??= string.Empty;
            return value.Contains(',') || value.Contains('"') || value.Contains('\n')
                ? "\"" + value.Replace("\"", "\"\"") + "\""
                : value;
        }
    }
}
