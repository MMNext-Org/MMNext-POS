using System;
using System.Collections.Generic;
using System.Drawing;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>One product label's data, already formatted for display.</summary>
    public sealed record LabelItem(string Name, string Code, string Sku, string PriceText);

    /// <summary>
    /// Declarative barcode-label layout. The eleven XtraReport barcode
    /// reports differed only in these values (label size in mm, column
    /// count, orientation, which fields show), so each one is now a template
    /// instance instead of a ~170-line XtraReport class. A new label stock
    /// size is a new template value, not a new report class.
    /// </summary>
    /// <param name="Title">Sheet title printed in the page header.</param>
    /// <param name="LabelWidthMm">Physical label width.</param>
    /// <param name="LabelHeightMm">Physical label height.</param>
    /// <param name="Columns">
    /// Labels per row; 0 fits as many columns as the page width allows.
    /// Fixed values model multi-column label rolls (2-col, 3-col) previewed
    /// and printed on an A4 sheet.
    /// </param>
    /// <param name="ShowPrice">Print the selling price under the barcode.</param>
    /// <param name="ShowSku">Print the SKU line (suppressed when it equals the code).</param>
    /// <param name="Landscape">Draw the sheet on landscape A4 (rotated stock).</param>
    public sealed record LabelTemplate(
        string Title,
        float LabelWidthMm,
        float LabelHeightMm,
        int Columns = 0,
        bool ShowPrice = false,
        bool ShowSku = true,
        bool Landscape = false)
    {
        public float GapXMm { get; init; } = 2f;

        public float GapYMm { get; init; } = 2f;
    }

    /// <summary>
    /// Paginated A4 sheet of barcode labels rendered from a
    /// <see cref="LabelTemplate"/>. Unlike the XtraReport reports it replaces
    /// (which never bound product data to their label controls), every item
    /// passed in is drawn: product name, Code 128 barcode of the product
    /// barcode/SKU, the code in human-readable form, and optionally SKU and
    /// price.
    /// </summary>
    public sealed class LabelSheetDocument : IReportDocument
    {
        private const float HeaderHeightMm = 12f;
        private const float SheetMarginMm = 8f;

        private readonly LabelTemplate _template;
        private readonly IReadOnlyList<LabelItem> _items;
        private readonly DateTime _printedAt;

        public LabelSheetDocument(LabelTemplate template, IReadOnlyList<LabelItem> items)
            : this(template, items, DateTime.Now)
        {
        }

        internal LabelSheetDocument(LabelTemplate template, IReadOnlyList<LabelItem> items, DateTime printedAt)
        {
            _template = template ?? throw new ArgumentNullException(nameof(template));
            _items = items ?? throw new ArgumentNullException(nameof(items));
            _printedAt = printedAt;
            PageSetup = template.Landscape
                ? ReportPageSetup.A4Landscape(SheetMarginMm)
                : ReportPageSetup.A4(SheetMarginMm);
        }

        public string Title => _template.Title;

        public ReportPageSetup PageSetup { get; }

        /// <summary>Labels per row after applying the template/page width.</summary>
        public int ColumnsPerPage
        {
            get
            {
                if (_template.Columns > 0)
                {
                    return _template.Columns;
                }

                float available = PageSetup.ContentWidthMm + _template.GapXMm;
                float slot = _template.LabelWidthMm + _template.GapXMm;
                return Math.Max(1, (int)Math.Floor(available / slot));
            }
        }

        /// <summary>Label rows that fit under the header on one page.</summary>
        public int RowsPerPage
        {
            get
            {
                float available = PageSetup.ContentHeightMm - HeaderHeightMm + _template.GapYMm;
                float slot = _template.LabelHeightMm + _template.GapYMm;
                return Math.Max(1, (int)Math.Floor(available / slot));
            }
        }

        public int LabelsPerPage => ColumnsPerPage * RowsPerPage;

        public int PageCount => Math.Max(1, (int)Math.Ceiling(_items.Count / (double)LabelsPerPage));

        public void DrawPage(Graphics graphics, int pageIndex)
        {
            ArgumentNullException.ThrowIfNull(graphics);
            if (pageIndex < 0 || pageIndex >= PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex));
            }

            DrawHeader(graphics, pageIndex);

            int columns = ColumnsPerPage;
            float gridWidth = (columns * _template.LabelWidthMm) + ((columns - 1) * _template.GapXMm);

            // Centre fixed-column grids (2-col/3-col rolls) on the sheet;
            // auto-fit grids already span the content width.
            float startX = PageSetup.MarginMm + Math.Max(0f, (PageSetup.ContentWidthMm - gridWidth) / 2f);
            float startY = PageSetup.MarginMm + HeaderHeightMm;

            int firstItem = pageIndex * LabelsPerPage;
            int lastItem = Math.Min(_items.Count, firstItem + LabelsPerPage);
            for (int i = firstItem; i < lastItem; i++)
            {
                int slot = i - firstItem;
                int column = slot % columns;
                int row = slot / columns;
                var bounds = new RectangleF(
                    startX + (column * (_template.LabelWidthMm + _template.GapXMm)),
                    startY + (row * (_template.LabelHeightMm + _template.GapYMm)),
                    _template.LabelWidthMm,
                    _template.LabelHeightMm);
                DrawLabel(graphics, bounds, _items[i]);
            }

            if (_items.Count == 0)
            {
                using var font = FontHelper.CreateMyanmarFont(11f);
                graphics.DrawString(
                    "No products to print.",
                    font,
                    Brushes.Gray,
                    new RectangleF(PageSetup.MarginMm, startY, PageSetup.ContentWidthMm, 10f),
                    CenteredFormat);
            }
        }

        private static StringFormat CenteredFormat => new()
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = StringFormatFlags.NoWrap
        };

        private void DrawHeader(Graphics graphics, int pageIndex)
        {
            float x = PageSetup.MarginMm;
            float width = PageSetup.ContentWidthMm;

            using var titleFont = FontHelper.CreateMyanmarFontBold(14f);
            using var metaFont = FontHelper.CreateMyanmarFont(8f);
            using var titleBrush = new SolidBrush(Color.FromArgb(0, 122, 204));

            graphics.DrawString(_template.Title, titleFont, titleBrush,
                new RectangleF(x, PageSetup.MarginMm, width * 0.6f, 8f),
                new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });

            string meta = $"{_items.Count} labels  |  Printed: {_printedAt:yyyy-MM-dd HH:mm}  |  Page {pageIndex + 1} of {PageCount}";
            graphics.DrawString(meta, metaFont, Brushes.Gray,
                new RectangleF(x + (width * 0.4f), PageSetup.MarginMm, width * 0.6f, 8f),
                new StringFormat { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap });

            using var rulePen = new Pen(Color.LightGray, 0.25f);
            float ruleY = PageSetup.MarginMm + HeaderHeightMm - 2f;
            graphics.DrawLine(rulePen, x, ruleY, x + width, ruleY);
        }

        private void DrawLabel(Graphics graphics, RectangleF bounds, LabelItem item)
        {
            using var borderPen = new Pen(Color.LightGray, 0.2f);
            graphics.DrawRectangle(borderPen, bounds.X, bounds.Y, bounds.Width, bounds.Height);

            float padding = 1.5f;
            float innerX = bounds.X + padding;
            float innerWidth = bounds.Width - (padding * 2f);
            float cursorY = bounds.Y + 1f;
            float remaining = bounds.Height - 2f;

            // Vertical budget, proportional to label height so 20 mm and
            // 30 mm stock share one layout: name, bars, code text, then the
            // optional SKU/price line.
            float nameHeight = Math.Clamp(bounds.Height * 0.22f, 3.5f, 7f);
            float codeTextHeight = Math.Clamp(bounds.Height * 0.16f, 2.8f, 5f);
            float footerHeight = (_template.ShowPrice || _template.ShowSku)
                ? Math.Clamp(bounds.Height * 0.18f, 3f, 5.5f)
                : 0f;
            float barsHeight = Math.Max(4f, remaining - nameHeight - codeTextHeight - footerHeight);

            float namePt = Math.Clamp(bounds.Height * 0.30f, 6f, 9.5f);
            using (var nameFont = FontHelper.CreateMyanmarFontBold(namePt))
            {
                graphics.DrawString(item.Name, nameFont, Brushes.Black,
                    new RectangleF(innerX, cursorY, innerWidth, nameHeight), CenteredFormat);
            }

            cursorY += nameHeight;
            if (Code128.CanEncode(item.Code))
            {
                Code128.Draw(graphics, new RectangleF(innerX, cursorY, innerWidth, barsHeight), item.Code);
            }

            cursorY += barsHeight;
            using (var codeFont = new Font("Consolas", Math.Clamp(bounds.Height * 0.22f, 5.5f, 8f)))
            {
                graphics.DrawString(item.Code, codeFont, Brushes.Black,
                    new RectangleF(innerX, cursorY, innerWidth, codeTextHeight), CenteredFormat);
            }

            cursorY += codeTextHeight;
            if (footerHeight > 0f)
            {
                string footer = BuildFooterText(item);
                if (footer.Length > 0)
                {
                    float footerPt = Math.Clamp(bounds.Height * 0.26f, 6f, 9f);
                    using var footerFont = _template.ShowPrice
                        ? FontHelper.CreateMyanmarFontBold(footerPt)
                        : FontHelper.CreateMyanmarFont(footerPt);
                    graphics.DrawString(footer, footerFont, Brushes.Black,
                        new RectangleF(innerX, cursorY, innerWidth, footerHeight), CenteredFormat);
                }
            }
        }

        private string BuildFooterText(LabelItem item)
        {
            bool showSku = _template.ShowSku
                && !string.IsNullOrWhiteSpace(item.Sku)
                && !string.Equals(item.Sku, item.Code, StringComparison.OrdinalIgnoreCase);

            if (_template.ShowPrice && showSku)
            {
                return $"{item.Sku}   {item.PriceText}";
            }

            if (_template.ShowPrice)
            {
                return item.PriceText;
            }

            return showSku ? item.Sku : string.Empty;
        }
    }
}
