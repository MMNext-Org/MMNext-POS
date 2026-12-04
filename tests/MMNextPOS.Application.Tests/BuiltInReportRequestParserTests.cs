using System;
using System.Collections.Generic;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class BuiltInReportRequestParserTests
    {
        [Theory]
        [InlineData("SALE_INVOICE", BuiltInReportKind.SaleInvoice)]
        [InlineData("rptSaleInvoice", BuiltInReportKind.SaleInvoice)]
        [InlineData("Sale Invoice", BuiltInReportKind.SaleInvoice)]
        [InlineData("SALE_RECEIPT", BuiltInReportKind.SaleReceipt)]
        [InlineData("rptSaleReceipt", BuiltInReportKind.SaleReceipt)]
        [InlineData("Daily Sales Summary", BuiltInReportKind.DailySaleSummary)]
        [InlineData("rptDailySaleSummary", BuiltInReportKind.DailySaleSummary)]
        [InlineData("PURCHASE_ORDER", BuiltInReportKind.PurchaseOrder)]
        [InlineData("rptPurchaseOrder", BuiltInReportKind.PurchaseOrder)]
        [InlineData("PURCHASE_INVOICE", BuiltInReportKind.PurchaseOrder)]
        [InlineData("rptPurchaseInvoice", BuiltInReportKind.PurchaseOrder)]
        [InlineData("PURCHASE_RETURN", BuiltInReportKind.PurchaseReturn)]
        [InlineData("rptPurchaseReturn", BuiltInReportKind.PurchaseReturn)]
        [InlineData("Purchase Return Invoice", BuiltInReportKind.PurchaseReturn)]
        [InlineData("PROFIT_LOSS", BuiltInReportKind.ProfitLoss)]
        [InlineData("rptProfitLoss", BuiltInReportKind.ProfitLoss)]
        [InlineData("Profit & Loss Statement", BuiltInReportKind.ProfitLoss)]
        [InlineData("SALE_HISTORY", BuiltInReportKind.SalesHistory)]
        [InlineData("rptSaleHistory", BuiltInReportKind.SalesHistory)]
        [InlineData("Sale History", BuiltInReportKind.SalesHistory)]
        [InlineData("STAR_REORDER", BuiltInReportKind.StarReorder)]
        [InlineData("rptStarReorder", BuiltInReportKind.StarReorder)]
        [InlineData("Reorder Level", BuiltInReportKind.StarReorder)]
        public void TryResolveKind_SupportedCodeOrDisplayName_ReturnsExpectedKind(
            string reportCode,
            BuiltInReportKind expectedKind)
        {
            var resolved = BuiltInReportRequestParser.TryResolveKind(reportCode, out var kind);

            Assert.True(resolved);
            Assert.Equal(expectedKind, kind);
        }

        [Fact]
        public void TryResolveKind_UnknownCode_ReturnsFalse()
        {
            var resolved = BuiltInReportRequestParser.TryResolveKind("UNSUPPORTED_REPORT", out _);

            Assert.False(resolved);
        }

        [Theory]
        [InlineData("PURCHASE_RETURN")]
        [InlineData("RPT_PURCHASE_RETURN")]
        [InlineData("PURCHASE_RETURN_INVOICE")]
        [InlineData("RPT_PURCHASE_RETURN_INVOICE")]
        public void NormalizePurchaseReturnCode_RecognizedAliases_ReturnsCanonicalCode(string reportCode)
        {
            Assert.Equal("PURCHASE_RETURN", BuiltInReportRequestParser.NormalizePurchaseReturnCode(reportCode));
        }

        [Theory]
        [InlineData("PURCHASE_ORDER")]
        [InlineData("PURCHASE_INVOICE")]
        [InlineData("PROFIT_LOSS")]
        public void NormalizePurchaseReturnCode_OtherCodes_RemainsUnchanged(string reportCode)
        {
            Assert.Equal(reportCode, BuiltInReportRequestParser.NormalizePurchaseReturnCode(reportCode));
        }

        [Theory]
        [InlineData("STAR_REORDER")]
        [InlineData("rptStarReorder")]
        [InlineData("Reorder Level")]
        public void NormalizeStarReorderCode_RecognizedAliases_ReturnsCanonicalCode(string reportCode)
        {
            Assert.Equal("STAR_REORDER", BuiltInReportRequestParser.NormalizeStarReorderCode(reportCode));
        }

        [Fact]
        public void Parse_SaleInvoiceByEntityId_ReadsPositiveId()
        {
            var request = BuiltInReportRequestParser.Parse(
                "SALE_INVOICE",
                new Dictionary<string, object> { ["entityid"] = 42 });

            Assert.Equal(BuiltInReportKind.SaleInvoice, request.Kind);
            Assert.Equal(42, request.SaleId);
            Assert.Null(request.SaleReference);
            Assert.Null(request.ReportDate);
        }

        [Fact]
        public void Parse_SaleReceiptByInvoiceNumber_PreservesTrimmedReference()
        {
            var request = BuiltInReportRequestParser.Parse(
                "SALE_RECEIPT",
                new Dictionary<string, object> { ["EntityCode"] = "  INV-2026-000042  " });

            Assert.Equal(BuiltInReportKind.SaleReceipt, request.Kind);
            Assert.Null(request.SaleId);
            Assert.Equal("INV-2026-000042", request.SaleReference);
        }

        [Fact]
        public void Parse_PurchaseOrderByEntityId_ReadsPositiveId()
        {
            var request = BuiltInReportRequestParser.Parse(
                "PURCHASE_ORDER",
                new Dictionary<string, object> { ["EntityId"] = 27 });

            Assert.Equal(BuiltInReportKind.PurchaseOrder, request.Kind);
            Assert.Equal(27, request.PurchaseId);
            Assert.Null(request.PurchaseReference);
        }

        [Fact]
        public void Parse_PurchaseOrderByOrderNumber_PreservesTrimmedReference()
        {
            var request = BuiltInReportRequestParser.Parse(
                "PURCHASE_ORDER",
                new Dictionary<string, object> { ["PurchaseOrderNo"] = "  PUR-2026-000027  " });

            Assert.Equal(BuiltInReportKind.PurchaseOrder, request.Kind);
            Assert.Null(request.PurchaseId);
            Assert.Equal("PUR-2026-000027", request.PurchaseReference);
        }

        [Fact]
        public void Parse_PurchaseReturnByEntityId_ReadsPositiveId()
        {
            var request = BuiltInReportRequestParser.Parse(
                "PURCHASE_RETURN",
                new Dictionary<string, object> { ["EntityId"] = 33 });

            Assert.Equal(BuiltInReportKind.PurchaseReturn, request.Kind);
            Assert.Equal(33, request.PurchaseReturnId);
            Assert.Null(request.SaleId);
            Assert.Null(request.PurchaseId);
        }

        [Fact]
        public void Parse_DailySummaryByDateOnly_NormalizesToDateBoundary()
        {
            var request = BuiltInReportRequestParser.Parse(
                "DAILY_SALE_SUMMARY",
                new Dictionary<string, object> { ["reportdate"] = new DateOnly(2026, 11, 28) });

            Assert.Equal(BuiltInReportKind.DailySaleSummary, request.Kind);
            Assert.Equal(new DateTime(2026, 11, 28), request.ReportDate);
            Assert.Null(request.SaleId);
        }

        [Fact]
        public void Parse_ProfitLossByDateRange_NormalizesCalendarDatesAndAllLocations()
        {
            var request = BuiltInReportRequestParser.Parse(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = new DateTime(2026, 11, 1, 12, 30, 0),
                    ["DateTo"] = new DateTime(2026, 11, 30, 18, 45, 0),
                    ["LocationId"] = 0
                });

            Assert.Equal(BuiltInReportKind.ProfitLoss, request.Kind);
            Assert.Equal(new DateTime(2026, 11, 1), request.FromDate);
            Assert.Equal(new DateTime(2026, 11, 30), request.ToDate);
            Assert.Equal(0, request.LocationId);
        }

        [Fact]
        public void Parse_ProfitLossWithoutValidDateRange_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "PROFIT_LOSS",
                    new Dictionary<string, object>
                    {
                        ["DateFrom"] = new DateTime(2026, 12, 1),
                        ["DateTo"] = new DateTime(2026, 11, 30)
                    }));

            Assert.Contains("From date cannot be after the To date", exception.Message);
        }

        [Fact]
        public void Parse_SalesHistoryByDateRange_NormalizesCalendarDates()
        {
            var request = BuiltInReportRequestParser.Parse(
                "SALE_HISTORY",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = new DateTime(2026, 11, 1, 12, 30, 0, DateTimeKind.Local),
                    ["DateTo"] = new DateTime(2026, 11, 30, 18, 45, 0, DateTimeKind.Local)
                });

            Assert.Equal(BuiltInReportKind.SalesHistory, request.Kind);
            Assert.Equal(new DateTime(2026, 11, 1), request.FromDate);
            Assert.Equal(new DateTime(2026, 11, 30), request.ToDate);
        }

        [Theory]
        [InlineData("2026-11-01T18:00:00Z", 2026, 11, 1)]
        [InlineData("2026-11-01T00:30:00+14:00", 2026, 10, 31)]
        public void Parse_SalesHistoryTimezoneQualifiedDate_UsesUtcCalendarDate(
            string fromDate,
            int year,
            int month,
            int day)
        {
            var request = BuiltInReportRequestParser.Parse(
                "SALE_HISTORY",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = fromDate,
                    ["DateTo"] = "2026-11-30"
                });

            Assert.Equal(new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Utc), request.FromDate);
        }

        [Theory]
        [InlineData("2026-11-01")]
        [InlineData("2026-11-01T00:30:00")]
        public void Parse_SalesHistoryDateWithoutTimezone_PreservesCalendarDate(string fromDate)
        {
            var request = BuiltInReportRequestParser.Parse(
                "SALE_HISTORY",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = fromDate,
                    ["DateTo"] = "2026-11-30"
                });

            Assert.Equal(new DateTime(2026, 11, 1), request.FromDate);
            Assert.Equal(DateTimeKind.Unspecified, request.FromDate!.Value.Kind);
        }

        [Fact]
        public void Parse_SalesHistoryWithoutValidDateRange_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "SALE_HISTORY",
                    new Dictionary<string, object>
                    {
                        ["DateFrom"] = new DateTime(2026, 12, 1),
                        ["DateTo"] = new DateTime(2026, 11, 30)
                    }));

            Assert.Contains("From date cannot be after the To date", exception.Message);
        }

        [Fact]
        public void Parse_StarReorder_RequiresAsOfDateAndPositiveLocation()
        {
            var asOfDate = new DateTime(2026, 11, 30, 19, 45, 0);

            var request = BuiltInReportRequestParser.Parse(
                "StarReorder",
                new Dictionary<string, object>
                {
                    ["AsOfDate"] = asOfDate,
                    ["LocationId"] = 7
                });

            Assert.Equal(BuiltInReportKind.StarReorder, request.Kind);
            Assert.Equal(new DateTime(2026, 11, 30), request.ReportDate);
            Assert.Equal(7, request.LocationId);
        }

        [Fact]
        public void Parse_StarReorderWithoutAsOfDate_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "STAR_REORDER",
                    new Dictionary<string, object> { ["LocationId"] = 7 }));

            Assert.Contains("as-of date is required", exception.Message);
        }

        [Fact]
        public void Parse_StarReorderWithoutLocation_ThrowsInsteadOfUsingLocationZero()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "STAR_REORDER",
                    new Dictionary<string, object> { ["AsOfDate"] = new DateTime(2026, 11, 30) }));

            Assert.Contains("positive location ID", exception.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData("not-a-location")]
        public void Parse_StarReorderWithInvalidLocation_Throws(object invalidLocationId)
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "STAR_REORDER",
                    new Dictionary<string, object>
                    {
                        ["AsOfDate"] = new DateTime(2026, 11, 30),
                        ["LocationId"] = invalidLocationId
                    }));

            Assert.Contains("positive integer", exception.Message);
        }

        [Fact]
        public void Parse_SaleReportWithoutIdOrInvoiceNumber_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse("SALE_INVOICE", new Dictionary<string, object>()));

            Assert.Contains("sale ID or invoice number", exception.Message);
        }

        [Fact]
        public void Parse_PurchaseOrderWithoutIdOrOrderNumber_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse("PURCHASE_ORDER", new Dictionary<string, object>()));

            Assert.Contains("purchase order ID or purchase order number", exception.Message);
        }

        [Fact]
        public void Parse_PurchaseReturnWithoutId_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse("PURCHASE_RETURN", new Dictionary<string, object>()));

            Assert.Contains("အပေါင်းကိန်းဖြစ်သော ID", exception.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-2)]
        [InlineData("not-an-id")]
        public void Parse_PurchaseReturnWithInvalidId_Throws(object invalidId)
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "PURCHASE_RETURN",
                    new Dictionary<string, object> { ["PurchaseReturnId"] = invalidId }));

            Assert.Contains("အပေါင်းကိန်း", exception.Message);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        [InlineData("not-an-id")]
        public void Parse_SaleReportWithInvalidEntityId_Throws(object invalidId)
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse(
                    "SALE_INVOICE",
                    new Dictionary<string, object> { ["EntityId"] = invalidId }));

            Assert.Contains("positive integer", exception.Message);
        }

        [Fact]
        public void Parse_DailySummaryWithoutDate_Throws()
        {
            var exception = Assert.Throws<ArgumentException>(() =>
                BuiltInReportRequestParser.Parse("DAILY_SALE_SUMMARY", new Dictionary<string, object>()));

            Assert.Contains("report date is required", exception.Message);
        }

        [Fact]
        public void Parse_UnsupportedReport_ThrowsInsteadOfProvidingPlaceholderOutput()
        {
            var exception = Assert.Throws<NotSupportedException>(() =>
                BuiltInReportRequestParser.Parse("UNSUPPORTED_REPORT", new Dictionary<string, object>()));

            Assert.Contains("No data-backed report", exception.Message);
        }
    }
}
