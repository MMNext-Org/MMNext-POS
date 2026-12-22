using System;
using System.Collections.Generic;
using System.Drawing.Imaging;
using System.IO;
using System.Text;

namespace MMNextPOS.WinForms.Reports.Engine
{
    /// <summary>
    /// Minimal dependency-free PDF writer for template-engine documents.
    /// Each page is rendered through the same GDI+ DrawPage path used for
    /// printing (so Pyidaungsu Myanmar shaping is preserved exactly as
    /// printed) and embedded as a JPEG image XObject sized to the paper.
    /// This replaces XtraReport.ExportToPdf for voucher/invoice/receipt
    /// reports, whose callers save the bytes as a .pdf file; summary
    /// tables keep their CSV byte contract. Trade-off: text is not
    /// selectable/searchable in the PDF — print preview remains the
    /// vector path. A text-based writer can replace this behind
    /// <see cref="IReportDocument"/> later without touching templates.
    /// </summary>
    public static class ReportPdf
    {
        private const float PointsPerMm = 72f / 25.4f;

        public static byte[] ToPdfBytes(IReportDocument document, int dpi = 200)
        {
            ArgumentNullException.ThrowIfNull(document);
            using var stream = new MemoryStream();
            WritePdf(document, stream, dpi);
            return stream.ToArray();
        }

        public static void WritePdf(IReportDocument document, Stream stream, int dpi = 200)
        {
            ArgumentNullException.ThrowIfNull(document);
            ArgumentNullException.ThrowIfNull(stream);

            var pageImages = new List<byte[]>(document.PageCount);
            for (int i = 0; i < document.PageCount; i++)
            {
                using var bitmap = ReportPrintHost.RenderPageBitmap(document, i, dpi);
                using var imageStream = new MemoryStream();
                bitmap.Save(imageStream, ImageFormat.Jpeg);
                pageImages.Add(imageStream.ToArray());
            }

            float widthPt = document.PageSetup.PaperWidthMm * PointsPerMm;
            float heightPt = document.PageSetup.PaperHeightMm * PointsPerMm;

            // Object layout: 1 catalog, 2 pages, then per page:
            // page object, content stream, image XObject.
            var offsets = new List<long>();
            using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);

            void WriteAscii(string text) => writer.Write(Encoding.ASCII.GetBytes(text));

            void BeginObject(int number)
            {
                while (offsets.Count < number)
                {
                    offsets.Add(0);
                }

                offsets[number - 1] = stream.Position;
                WriteAscii($"{number} 0 obj\n");
            }

            WriteAscii("%PDF-1.4\n%\xE2\xE3\xCF\xD3\n");

            BeginObject(1);
            WriteAscii("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            BeginObject(2);
            var kids = new StringBuilder();
            for (int i = 0; i < pageImages.Count; i++)
            {
                kids.Append($"{3 + (i * 3)} 0 R ");
            }

            WriteAscii($"<< /Type /Pages /Kids [{kids}] /Count {pageImages.Count} >>\nendobj\n");

            for (int i = 0; i < pageImages.Count; i++)
            {
                int pageObj = 3 + (i * 3);
                int contentObj = pageObj + 1;
                int imageObj = pageObj + 2;
                byte[] jpeg = pageImages[i];
                using var bitmapInfo = new MemoryStream(jpeg);
                using var image = System.Drawing.Image.FromStream(bitmapInfo);

                BeginObject(pageObj);
                WriteAscii(
                    $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {widthPt:0.##} {heightPt:0.##}] " +
                    $"/Resources << /XObject << /Im{i} {imageObj} 0 R >> >> /Contents {contentObj} 0 R >>\nendobj\n");

                string content = $"q {widthPt:0.##} 0 0 {heightPt:0.##} 0 0 cm /Im{i} Do Q\n";
                BeginObject(contentObj);
                WriteAscii($"<< /Length {Encoding.ASCII.GetByteCount(content)} >>\nstream\n");
                WriteAscii(content);
                WriteAscii("endstream\nendobj\n");

                BeginObject(imageObj);
                WriteAscii(
                    $"<< /Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} " +
                    $"/ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
                writer.Write(jpeg);
                WriteAscii("\nendstream\nendobj\n");
            }

            long xrefPosition = stream.Position;
            int objectCount = 2 + (pageImages.Count * 3);
            WriteAscii($"xref\n0 {objectCount + 1}\n");
            WriteAscii("0000000000 65535 f \n");
            for (int i = 1; i <= objectCount; i++)
            {
                WriteAscii($"{offsets[i - 1]:0000000000} 00000 n \n");
            }

            WriteAscii($"trailer\n<< /Size {objectCount + 1} /Root 1 0 R >>\nstartxref\n{xrefPosition}\n%%EOF\n");
            writer.Flush();
        }
    }
}
