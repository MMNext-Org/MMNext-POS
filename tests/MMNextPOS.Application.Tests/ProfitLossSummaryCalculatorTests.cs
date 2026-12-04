using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class ProfitLossSummaryCalculatorTests
    {
        [Fact]
        public void Calculate_AggregatesFinancialAmountsAndReconcilesMargins()
        {
            var reports = new[]
            {
                new StarProfitLossReport { TotalRevenue = 100m, CostOfGoodsSold = 40m, OperatingExpenses = 10m },
                new StarProfitLossReport { TotalRevenue = 300m, CostOfGoodsSold = 120m, OperatingExpenses = 30m }
            };

            var summary = ProfitLossSummaryCalculator.Calculate(reports);

            Assert.Equal(400m, summary.TotalRevenue);
            Assert.Equal(160m, summary.CostOfGoodsSold);
            Assert.Equal(240m, summary.GrossProfit);
            Assert.Equal(60m, summary.GrossMarginPercent);
            Assert.Equal(40m, summary.OperatingExpenses);
            Assert.Equal(200m, summary.NetProfit);
            Assert.Equal(50m, summary.NetMarginPercent);
            Assert.Equal(25m, ProfitLossSummaryCalculator.CalculateRevenueSharePercent(100m, summary.TotalRevenue));
            Assert.Equal(75m, ProfitLossSummaryCalculator.CalculateRevenueSharePercent(300m, summary.TotalRevenue));
        }

        [Fact]
        public void Calculate_EmptyRows_ReturnsZeroTotalsAndMargins()
        {
            var summary = ProfitLossSummaryCalculator.Calculate(Array.Empty<StarProfitLossReport>());

            Assert.Equal(0m, summary.TotalRevenue);
            Assert.Equal(0m, summary.CostOfGoodsSold);
            Assert.Equal(0m, summary.GrossProfit);
            Assert.Equal(0m, summary.GrossMarginPercent);
            Assert.Equal(0m, summary.OperatingExpenses);
            Assert.Equal(0m, summary.NetProfit);
            Assert.Equal(0m, summary.NetMarginPercent);
            Assert.Equal(0m, ProfitLossSummaryCalculator.CalculateRevenueSharePercent(10m, summary.TotalRevenue));
        }
    }
}
