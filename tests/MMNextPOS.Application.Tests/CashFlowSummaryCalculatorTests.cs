using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class CashFlowSummaryCalculatorTests
    {
        [Fact]
        public void Calculate_MultiDayRows_UsesPeriodBalancesAndSumsDailyFlows()
        {
            var earlierReport = new StarCashFlowReport
            {
                ReportDate = new DateTime(2026, 11, 1),
                OpeningBalance = 100m,
                TotalSales = 20m,
                TotalPurchases = 5m,
                TotalExpenses = 3m,
                TotalCollections = 6m,
                TotalPayments = 2m,
                ClosingBalance = 116m
            };
            var laterReport = new StarCashFlowReport
            {
                ReportDate = new DateTime(2026, 11, 2),
                OpeningBalance = 116m,
                TotalSales = 10m,
                TotalPurchases = 4m,
                TotalExpenses = 2m,
                TotalCollections = 3m,
                TotalPayments = 1m,
                ClosingBalance = 122m
            };

            var summary = CashFlowSummaryCalculator.Calculate(new[] { laterReport, earlierReport });

            Assert.Equal(100m, summary.OpeningBalance);
            Assert.Equal(30m, summary.TotalSales);
            Assert.Equal(9m, summary.TotalPurchases);
            Assert.Equal(5m, summary.TotalExpenses);
            Assert.Equal(9m, summary.TotalCollections);
            Assert.Equal(3m, summary.TotalPayments);
            Assert.Equal(122m, summary.ClosingBalance);
            Assert.Equal(22m, summary.NetCashFlow);
        }

        [Fact]
        public void Calculate_NoRows_ReturnsZeroSummary()
        {
            var summary = CashFlowSummaryCalculator.Calculate(Array.Empty<StarCashFlowReport>());

            Assert.Equal(new CashFlowSummary(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m), summary);
        }
    }
}
