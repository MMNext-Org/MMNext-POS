using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class ReportsViewerFormTests
    {
        [Theory]
        [InlineData("PURCHASE_RETURN")]
        [InlineData("RPT_PURCHASE_RETURN")]
        [InlineData("PURCHASE_RETURN_INVOICE")]
        [InlineData("RPT_PURCHASE_RETURN_INVOICE")]
        public void ReportMenuItem_PurchaseReturnAlias_UsesCanonicalCodeAndDisplayName(string reportCode)
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = reportCode,
                Name = "Purchase return alias"
            });

            Assert.Equal("PURCHASE_RETURN", menuItem.ReportCode);
            Assert.Equal("Purchase Return", menuItem.DisplayName);
        }

        [Fact]
        public void ReportMenuItem_CustomCodeWithPurchaseReturnName_PreservesCustomRoute()
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = "CUSTOM_REPORT_CODE",
                Name = "RPT_PURCHASE_RETURN"
            });

            Assert.Equal("CUSTOM_REPORT_CODE", menuItem.ReportCode);
            Assert.Equal("RPT_PURCHASE_RETURN", menuItem.DisplayName);
        }

        [Theory]
        [InlineData("PURCHASE_RETURN")]
        [InlineData("RPT_PURCHASE_RETURN")]
        [InlineData("PURCHASE_RETURN_INVOICE")]
        [InlineData("RPT_PURCHASE_RETURN_INVOICE")]
        public void NormalizeReportCodeForParameterRouting_PurchaseReturnAlias_ReturnsCanonicalCode(string reportCode)
        {
            Assert.Equal(
                "PURCHASE_RETURN",
                ReportsViewerForm.NormalizeReportCodeForParameterRouting(reportCode));
        }

        [Theory]
        [InlineData("PURCHASE_INVOICE")]
        [InlineData("RPT_PURCHASE_ORDER")]
        public void ReportMenuItem_PurchaseOrderAlias_RetainsCanonicalPurchaseOrderRouting(string reportCode)
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = reportCode,
                Name = "Purchase order alias"
            });

            Assert.Equal("PURCHASE_ORDER", menuItem.ReportCode);
            Assert.Equal("Purchase Order", menuItem.DisplayName);
        }

        [Theory]
        [InlineData("StarReorder")]
        [InlineData("rptStarReorder")]
        [InlineData("STAR_REORDER")]
        public void ReportMenuItem_StarReorderAlias_UsesCanonicalCodeAndName(string reportCode)
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = reportCode,
                Name = "Reorder alias"
            });

            Assert.Equal("STAR_REORDER", menuItem.ReportCode);
            Assert.Equal("Reorder Level", menuItem.DisplayName);
        }

        [Fact]
        public void ReportMenuItem_CustomCodeWithStarReorderName_PreservesCustomRoute()
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = "CUSTOM_REPORT_CODE",
                Name = "Reorder Level"
            });

            Assert.Equal("CUSTOM_REPORT_CODE", menuItem.ReportCode);
            Assert.Equal("Reorder Level", menuItem.DisplayName);
        }

        [Fact]
        public void ReportMenuItem_CustomCodeWithSalesHistoryName_PreservesCustomRoute()
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = "CUSTOM_PNL",
                Name = "Sale History"
            });

            Assert.Equal("CUSTOM_PNL", menuItem.ReportCode);
            Assert.Equal("Sale History", menuItem.DisplayName);
        }

        [Theory]
        [InlineData("StarReorder")]
        [InlineData("rptStarReorder")]
        [InlineData("Reorder Level")]
        public void NormalizeReportCodeForParameterRouting_StarReorderAlias_ReturnsCanonicalCode(string reportCode)
        {
            Assert.Equal("STAR_REORDER", ReportsViewerForm.NormalizeReportCodeForParameterRouting(reportCode));
        }

        [Theory]
        [InlineData("SALE_HISTORY")]
        [InlineData("RPT_SALE_HISTORY")]
        [InlineData("rptSaleHistory")]
        [InlineData("Sale History")]
        public void NormalizeReportCodeForParameterRouting_SalesHistoryAlias_ReturnsCanonicalCode(string reportCode)
        {
            Assert.Equal("SALE_HISTORY", ReportsViewerForm.NormalizeReportCodeForParameterRouting(reportCode));
        }

        [Fact]
        public void GetSelectableLocations_OnlyReturnsActiveLocationsWithPositiveIdsInDisplayOrder()
        {
            var locations = new List<Location>
            {
                new() { Id = 4, Name = "Later", IsActive = true, DisplayOrder = 2 },
                new() { Id = 0, Name = "Unassigned", IsActive = true, DisplayOrder = 0 },
                new() { Id = 2, Name = "Inactive", IsActive = false, DisplayOrder = 1 },
                new() { Id = 3, Name = "First", IsActive = true, DisplayOrder = 1 }
            };

            var selectableLocations = ReportsViewerForm.GetSelectableLocations(locations);

            Assert.Equal(new[] { 3, 4 }, selectableLocations.Select(location => location.Id));
        }

        [Fact]
        public void ReportMenuItem_UnknownCode_RemainsUnchanged()
        {
            var menuItem = new ReportsViewerForm.ReportMenuItem(new ReportMenus
            {
                Code = "CUSTOM_REPORT_CODE",
                Name = "Custom report"
            });

            Assert.Equal("CUSTOM_REPORT_CODE", menuItem.ReportCode);
            Assert.Equal("Custom report", menuItem.DisplayName);
        }

        [Fact]
        public void NormalizeReportCodeForParameterRouting_UnknownCode_RemainsUnchanged()
        {
            Assert.Equal(
                "CUSTOM_REPORT_CODE",
                ReportsViewerForm.NormalizeReportCodeForParameterRouting("CUSTOM_REPORT_CODE"));
        }
    }
}
