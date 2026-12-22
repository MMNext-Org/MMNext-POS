using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MMNextPOS.WinForms.Reports.Engine;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    /// <summary>
    /// Template-engine vouchers/slips/invoices (Reports/REPORTS-MIGRATION.md):
    /// paper setups, thermal content-sized height, signature lines and
    /// PDF/CSV export. These run without a printer or database.
    /// </summary>
    public class VoucherReportEngineTests
    {
        private static VoucherTemplate Template(VoucherPaper paper, bool signatures = false) => new(
            "Stock Transfer Voucher",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Total", 1.1f, ReportTextAlign.Right)
            },
            paper,
            signatures);

        private static List<TableRow> Rows(int count) =>
            Enumerable.Range(1, count)
                .Select(i => new TableRow(new string?[] { $"Product {i}", i.ToString(), $"K {i * 1000:N2}" }))
                .ToList();

        [Theory]
        [InlineData(VoucherPaper.A4, 210f, 297f)]
        [InlineData(VoucherPaper.A5, 148f, 210f)]
        public void Document_FixedPaper_UsesPaperSize(VoucherPaper paper, float width, float height)
        {
            var doc = new VoucherReportDocument(
                Template(paper), new[] { "Voucher #: V-1" }, Rows(2), new[] { "Total: K 3,000.00" });

            Assert.Equal(width, doc.PageSetup.PaperWidthMm);
            Assert.Equal(height, doc.PageSetup.PaperHeightMm);
            Assert.Equal(1, doc.PageCount);
        }

        [Fact]
        public void Document_Thermal_80MmWide_SinglePage_HeightGrowsWithRows()
        {
            var small = new VoucherReportDocument(
                Template(VoucherPaper.Thermal80), new[] { "Date: 2026-12-22" }, Rows(2),
                new[] { "Total: K 3,000.00" });
            var large = new VoucherReportDocument(
                Template(VoucherPaper.Thermal80), new[] { "Date: 2026-12-22" }, Rows(60),
                new[] { "Total: K 3,000.00" });

            Assert.Equal(80f, small.PageSetup.PaperWidthMm);
            Assert.Equal(1, small.PageCount);
            Assert.Equal(1, large.PageCount);
            Assert.True(large.PageSetup.PaperHeightMm > small.PageSetup.PaperHeightMm);
        }

        [Fact]
        public void Document_Signatures_AppearInCsvExport()
        {
            var doc = new VoucherReportDocument(
                Template(VoucherPaper.A4, signatures: true),
                new[] { "Voucher #: V-1" }, Rows(1), new[] { "Total: K 1,000.00" });

            string csv = Encoding.UTF8.GetString(doc.ToCsvBytes());

            Assert.Contains("Stock Transfer Voucher", csv);
            Assert.Contains("Voucher #: V-1", csv);
            Assert.Contains("Prepared by:", csv);
            Assert.Contains("Approved by:", csv);
        }

        [Fact]
        public void ToPdfBytes_ProducesPdfHeaderAndEof()
        {
            var doc = new VoucherReportDocument(
                Template(VoucherPaper.A5), new[] { "Customer: Walk-in" }, Rows(3),
                new[] { "Total: K 6,000.00" });

            byte[] bytes = doc.ToPdfBytes(dpi: 72);

            Assert.Equal("%PDF-1.4", Encoding.ASCII.GetString(bytes.Take(8).ToArray()));
            Assert.Contains("%%EOF", Encoding.ASCII.GetString(bytes.TakeLast(32).ToArray()));
            Assert.Contains("/DCTDecode", Encoding.ASCII.GetString(bytes));
        }
    }
}
