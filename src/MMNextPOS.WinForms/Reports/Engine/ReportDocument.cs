using System;
using System.Drawing;
using System.Drawing.Printing;
using System.Windows.Forms;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>
    /// Physical page description for a report document. All measurements are in
    /// millimetres so templates can be written in the units printed on label
    /// stock and thermal paper (40x30 mm, 80 mm slip, A4, A5) instead of
    /// XtraReport hundredths-of-an-inch.
    /// PaperWidthMm/PaperHeightMm describe the page as drawn (already swapped
    /// for landscape); <see cref="Landscape"/> only tells the printer driver.
    /// </summary>
    public sealed record ReportPageSetup(
        float PaperWidthMm,
        float PaperHeightMm,
        float MarginMm,
        bool Landscape = false)
    {
        public static ReportPageSetup A4(float marginMm = 12f) => new(210f, 297f, marginMm);

        public static ReportPageSetup A4Landscape(float marginMm = 12f) => new(297f, 210f, marginMm, Landscape: true);

        public static ReportPageSetup A5(float marginMm = 10f) => new(148f, 210f, marginMm);

        /// <summary>Printable width inside the margins, in mm.</summary>
        public float ContentWidthMm => PaperWidthMm - (MarginMm * 2f);

        /// <summary>Printable height inside the margins, in mm.</summary>
        public float ContentHeightMm => PaperHeightMm - (MarginMm * 2f);
    }

    /// <summary>
    /// A paginated, printable report produced by a template. This replaces
    /// XtraReport as the unit the print/preview host works with:
    /// a report class queries its data, fills a template, and hands the
    /// resulting document to <see cref="ReportPrintHost"/>.
    /// </summary>
    public interface IReportDocument
    {
        string Title { get; }

        ReportPageSetup PageSetup { get; }

        int PageCount { get; }

        /// <summary>
        /// Draws one page. The graphics surface is in millimetre units with
        /// the origin at the top-left corner of the physical paper, so
        /// templates position content with absolute mm coordinates and apply
        /// <see cref="ReportPageSetup.MarginMm"/> themselves.
        /// </summary>
        void DrawPage(Graphics graphics, int pageIndex);
    }

    /// <summary>
    /// Native print/preview host for <see cref="IReportDocument"/> based on
    /// System.Drawing.Printing. No third-party dependency: PrintPreviewDialog
    /// and PrintDialog are part of WinForms, and the same drawing code path
    /// serves preview, physical printers (including label/thermal printers
    /// with custom paper sizes) and bitmap rendering for tests/thumbnails.
    /// PDF output is available through the "Microsoft Print to PDF" printer;
    /// a direct PDF writer can be added behind IReportDocument later without
    /// changing any template (see REPORTS-MIGRATION.md).
    /// </summary>
    public static class ReportPrintHost
    {
        private const float HundredthsInchPerMm = 100f / 25.4f;
        private const float MmPerHundredthInch = 25.4f / 100f;

        public static PrintDocument CreatePrintDocument(IReportDocument document)
        {
            ArgumentNullException.ThrowIfNull(document);

            var setup = document.PageSetup;
            var printDocument = new PrintDocument
            {
                DocumentName = document.Title,
                OriginAtMargins = false
            };

            // PaperSize is expressed in hundredths of an inch and, together
            // with Landscape, describes the sheet as fed to the printer.
            int paperWidth = (int)Math.Round((setup.Landscape ? setup.PaperHeightMm : setup.PaperWidthMm) * HundredthsInchPerMm);
            int paperHeight = (int)Math.Round((setup.Landscape ? setup.PaperWidthMm : setup.PaperHeightMm) * HundredthsInchPerMm);
            printDocument.DefaultPageSettings.PaperSize = new PaperSize("MMNextPOS", paperWidth, paperHeight);
            printDocument.DefaultPageSettings.Landscape = setup.Landscape;

            // The document owns its margins (label alignment depends on it),
            // so the driver margins are zeroed and DrawPage works from the
            // physical paper edge.
            printDocument.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

            int pageIndex = 0;
            printDocument.BeginPrint += (_, _) => pageIndex = 0;
            printDocument.PrintPage += (_, e) =>
            {
                var graphics = e.Graphics
                    ?? throw new InvalidOperationException("PrintPage raised without a graphics surface.");
                graphics.PageUnit = GraphicsUnit.Millimeter;

                // Graphics origin sits at the printer's hard-margin offset;
                // shift it back to the physical paper corner so template
                // coordinates are absolute. Hard margins are reported in
                // hundredths of an inch.
                graphics.TranslateTransform(
                    -e.PageSettings.HardMarginX * MmPerHundredthInch,
                    -e.PageSettings.HardMarginY * MmPerHundredthInch);

                document.DrawPage(graphics, pageIndex);
                pageIndex++;
                e.HasMorePages = pageIndex < document.PageCount;
            };

            return printDocument;
        }

        /// <summary>Shows the native print-preview dialog for the document.</summary>
        public static void ShowPreview(IWin32Window? owner, IReportDocument document)
        {
            using var printDocument = CreatePrintDocument(document);
            using var preview = new PrintPreviewDialog
            {
                Document = printDocument,
                UseAntiAlias = true,
                WindowState = FormWindowState.Maximized,
                Text = document.Title
            };
            preview.ShowDialog(owner);
        }

        /// <summary>Shows the printer-picker dialog, then prints.</summary>
        public static void Print(IWin32Window? owner, IReportDocument document)
        {
            using var printDocument = CreatePrintDocument(document);
            using var dialog = new PrintDialog
            {
                Document = printDocument,
                UseEXDialog = true
            };
            if (dialog.ShowDialog(owner) == DialogResult.OK)
            {
                printDocument.Print();
            }
        }

        /// <summary>
        /// Renders one page to a bitmap. Used for thumbnails and for tests
        /// that assert a template actually draws its data.
        /// </summary>
        public static Bitmap RenderPageBitmap(IReportDocument document, int pageIndex, int dpi = 150)
        {
            ArgumentNullException.ThrowIfNull(document);
            if (pageIndex < 0 || pageIndex >= document.PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex));
            }

            var setup = document.PageSetup;
            int widthPx = Math.Max(1, (int)Math.Round(setup.PaperWidthMm / 25.4f * dpi));
            int heightPx = Math.Max(1, (int)Math.Round(setup.PaperHeightMm / 25.4f * dpi));

            var bitmap = new Bitmap(widthPx, heightPx);
            bitmap.SetResolution(dpi, dpi);
            using var graphics = Graphics.FromImage(bitmap);
            graphics.Clear(Color.White);
            graphics.PageUnit = GraphicsUnit.Millimeter;
            document.DrawPage(graphics, pageIndex);
            return bitmap;
        }
    }
}
