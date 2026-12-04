using System.IO;
using System.Linq;
using System.Text;
using DevExpress.XtraReports.UI;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports;
using Moq;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class SaleReceiptPreviewReportTests
    {
        [Fact]
        public void SaleReceiptPreviewReport_ContainsReceiptTextAndExportsPdf()
        {
            const string receiptText = "SALE RECEIPT\nInvoice: INV-2026-000042\nTotal: 8.00";
            var translationService = new Mock<ITranslationService>();
            translationService.SetupGet(service => service.CurrentLanguage).Returns(LanguageType.English);
            using var report = new SaleReceiptPreviewReport(receiptText, translationService.Object);

            var detailBand = Assert.Single(report.Bands.OfType<DetailBand>());
            var receiptLabel = Assert.Single(detailBand.Controls.OfType<XRLabel>());
            Assert.Equal(receiptText, receiptLabel.Text);

            using var pdfStream = new MemoryStream();
            report.ExportToPdf(pdfStream);
            var pdf = pdfStream.ToArray();

            Assert.True(pdf.Length > 5);
            Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdf, 0, 5));
        }
    }
}
