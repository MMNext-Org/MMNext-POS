using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MMNextPOS.WinForms.Reports.Engine;
using Xunit;

namespace MMNextPOS.WinForms.Tests
{
    /// <summary>
    /// Template-engine summary tables (Reports/REPORTS-MIGRATION.md):
    /// pagination, totals/summary placement and CSV export. These run
    /// without a printer or database.
    /// </summary>
    public class TableReportEngineTests
    {
        private static TableTemplate Template(bool landscape = false) => new(
            "Monthly Sales Report",
            new[]
            {
                new TableColumn("Month", 1f, ReportTextAlign.Center),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            },
            landscape);

        private static List<TableRow> Rows(int count) =>
            Enumerable.Range(1, count)
                .Select(i => new TableRow(new string?[] { $"2026-{i:00}", i.ToString(), $"K {i * 1000:N2}" }))
                .ToList();

        [Fact]
        public void Document_EmptyRows_StillOnePage()
        {
            var doc = new TableReportDocument(
                Template(), new[] { "Date Range: 2026-12-01 to 2026-12-31" },
                Array.Empty<TableRow>(), null, new[] { "Total Months: 0" });

            Assert.Equal(1, doc.PageCount);
            Assert.Equal(0, doc.RowsOnPage(0));
        }

        [Fact]
        public void Document_ManyRows_PaginatesAndCoversAllRows()
        {
            var doc = new TableReportDocument(
                Template(), Array.Empty<string>(), Rows(200));

            Assert.True(doc.PageCount > 1);
            int covered = Enumerable.Range(0, doc.PageCount).Sum(doc.RowsOnPage);
            Assert.Equal(200, covered);
            // Header repeats, so later pages hold at least as many rows as
            // the first (which also carries company/title block).
            Assert.True(doc.RowsOnPage(1) >= doc.RowsOnPage(0));
        }

        [Fact]
        public void Document_Landscape_WiderThanPortrait()
        {
            var portrait = new TableReportDocument(Template(), Array.Empty<string>(), Rows(1));
            var landscape = new TableReportDocument(Template(landscape: true), Array.Empty<string>(), Rows(1));

            Assert.True(landscape.PageSetup.ContentWidthMm > portrait.PageSetup.ContentWidthMm);
            Assert.True(landscape.PageSetup.Landscape);
        }

        [Fact]
        public void ToCsvBytes_ContainsTitleHeaderRowsTotalsAndBom()
        {
            var doc = new TableReportDocument(
                Template(),
                new[] { "Date Range: 2026-12-01 to 2026-12-31" },
                Rows(2),
                new string?[] { "Total", "3", "K 3,000.00" },
                new[] { "Total Months: 2" });

            byte[] bytes = doc.ToCsvBytes();

            Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes.Take(3).ToArray());
            string csv = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Monthly Sales Report", csv);
            Assert.Contains("Month,Sales Count,Total Amount", csv);
            Assert.Contains("2026-01,1,\"K 1,000.00\"", csv);
            Assert.Contains("Total,3,\"K 3,000.00\"", csv);
            Assert.Contains("Total Months: 2", csv);
        }

        [Fact]
        public void ToCsvBytes_ShortAndNullCells_ArePadded()
        {
            var doc = new TableReportDocument(
                Template(), Array.Empty<string>(),
                new[] { new TableRow(new string?[] { "Section", null }) });

            string csv = Encoding.UTF8.GetString(doc.ToCsvBytes());
            Assert.Contains("Section,,", csv);
        }

        [Fact]
        public void RenderPageBitmap_DrawsWithoutThrowing()
        {
            var doc = new TableReportDocument(
                Template(),
                new[] { "Date Range: 2026-12-01 to 2026-12-31" },
                Rows(5),
                new string?[] { "Total", "15", "K 15,000.00" },
                new[] { "Total Months: 5" });

            using var bitmap = ReportPrintHost.RenderPageBitmap(doc, 0, dpi: 72);
            Assert.True(bitmap.Width > 0);
            Assert.True(bitmap.Height > 0);
        }
    }
}
