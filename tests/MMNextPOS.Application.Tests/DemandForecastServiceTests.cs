using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class DemandForecastServiceTests
    {
        private static readonly DateTime Today = new(2026, 12, 22);
        private readonly DemandForecastService _service = new();

        private static List<DailySale> SteadySales(int perDay, int days = 28)
            => Enumerable.Range(0, days)
                .Select(i => new DailySale(Today.AddDays(-i), perDay))
                .ToList();

        [Fact]
        public void SteadySales_ForecastsSameRate_AndStockoutDays()
        {
            var result = _service.Forecast(
                new ForecastInput(1, "Rice", StockQuantity: 70, ReorderPoint: null, SteadySales(10)),
                Today);

            Assert.Equal(10m, result.AverageDailySales);
            Assert.Equal(10m, result.ForecastDailySales);
            Assert.Equal(7, result.DaysUntilStockout);
        }

        [Fact]
        public void LowStock_NeedsReorder_WithSuggestedQuantity()
        {
            // 10/day, lead 7 + cover 14 = 210 target; stock 50 -> order 160.
            var result = _service.Forecast(
                new ForecastInput(1, "Rice", StockQuantity: 50, ReorderPoint: null, SteadySales(10)),
                Today);

            Assert.True(result.NeedsReorder);
            Assert.Equal(160, result.SuggestedReorderQuantity);
        }

        [Fact]
        public void HealthyStock_NoReorder()
        {
            var result = _service.Forecast(
                new ForecastInput(1, "Rice", StockQuantity: 500, ReorderPoint: null, SteadySales(10)),
                Today);

            Assert.False(result.NeedsReorder);
            Assert.Equal(0, result.SuggestedReorderQuantity);
        }

        [Fact]
        public void NoSales_IsSlowMoving_NoStockout()
        {
            var result = _service.Forecast(
                new ForecastInput(2, "Dead stock", StockQuantity: 30, ReorderPoint: null,
                    new List<DailySale>()),
                Today);

            Assert.True(result.IsSlowMoving);
            Assert.Null(result.DaysUntilStockout);
            Assert.False(result.NeedsReorder);
        }

        [Fact]
        public void RisingTrend_ForecastAbovePlainAverage_Clamped()
        {
            var history = new List<DailySale>();
            for (var i = 7; i < 28; i++) history.Add(new DailySale(Today.AddDays(-i), 10));
            for (var i = 0; i < 7; i++) history.Add(new DailySale(Today.AddDays(-i), 40));

            var result = _service.Forecast(
                new ForecastInput(3, "Trending", StockQuantity: 1000, ReorderPoint: null, history),
                Today);

            Assert.True(result.ForecastDailySales > result.AverageDailySales);
            // Trend clamp: forecast cannot exceed 1.5x the weighted average,
            // and weighted average itself is below the last-7 rate of 40.
            Assert.True(result.ForecastDailySales <= 40m);
        }

        [Fact]
        public void ForecastAll_ReorderItemsFirst()
        {
            var results = _service.ForecastAll(new[]
            {
                new ForecastInput(1, "Healthy", 500, null, SteadySales(10)),
                new ForecastInput(2, "Urgent", 10, null, SteadySales(10)),
            }, Today);

            Assert.Equal(2, results[0].ProductId);
            Assert.True(results[0].NeedsReorder);
        }
    }
}
