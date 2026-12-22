using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SalePlanServiceTests
    {
        private static readonly DateTime Today = new(2026, 12, 22);
        private readonly SalePlanService _service = new(new DemandForecastService());

        private static List<DailySale> SteadySales(int perDay, int days = 28)
            => Enumerable.Range(0, days)
                .Select(i => new DailySale(Today.AddDays(-i), perDay))
                .ToList();

        [Fact]
        public void DeadStock_GetsClearanceDiscount()
        {
            var plan = _service.BuildPlan(new[]
            {
                new SalePlanInput(1, "Dead", 1, StockQuantity: 40, UnitPrice: 1000m, UnitCost: 500m,
                    new List<DailySale>())
            }, Today);

            var s = Assert.Single(plan);
            Assert.Equal(SalePlanAction.ClearanceDiscount, s.Action);
            Assert.Equal(25m, s.SuggestedDiscountPercent);
            Assert.Equal(750m, s.PromoPrice);
            Assert.Null(s.DaysOfCover);
            Assert.Equal(20000m, s.TiedUpCapital);
        }

        [Fact]
        public void SlowCover_BundlesWithSameCategoryBestSeller()
        {
            // Slow: 1/day, stock 120 -> 120 days cover (>90, <180).
            // Best seller same category: 20/day.
            var plan = _service.BuildPlan(new[]
            {
                new SalePlanInput(1, "Slow", 7, StockQuantity: 120, UnitPrice: 2000m, UnitCost: 1000m, SteadySales(1)),
                new SalePlanInput(2, "Hot", 7, StockQuantity: 100, UnitPrice: 3000m, UnitCost: 1500m, SteadySales(20)),
                new SalePlanInput(3, "OtherCatHot", 9, StockQuantity: 100, UnitPrice: 3000m, UnitCost: 1500m, SteadySales(30))
            }, Today);

            var s = Assert.Single(plan);
            Assert.Equal(1, s.ProductId);
            Assert.Equal(SalePlanAction.BundleWithBestSeller, s.Action);
            Assert.Equal(2, s.BundleWithProductId);
            Assert.Equal(15m, s.SuggestedDiscountPercent);
            Assert.Equal(120, s.DaysOfCover);
        }

        [Fact]
        public void Discount_CappedToKeepMarginOverCost()
        {
            // Price 1000, cost 900 -> floor 945 -> max discount 5.5%.
            var plan = _service.BuildPlan(new[]
            {
                new SalePlanInput(1, "Thin margin", 1, StockQuantity: 10, UnitPrice: 1000m, UnitCost: 900m,
                    new List<DailySale>())
            }, Today);

            var s = Assert.Single(plan);
            Assert.Equal(5.5m, s.SuggestedDiscountPercent);
            Assert.Equal(945m, s.PromoPrice);
        }

        [Fact]
        public void HealthyStock_NoSuggestion()
        {
            var plan = _service.BuildPlan(new[]
            {
                new SalePlanInput(1, "Rice", 1, StockQuantity: 70, UnitPrice: 1000m, UnitCost: 600m, SteadySales(10))
            }, Today);

            Assert.Empty(plan);
        }

        [Fact]
        public void SortedByTiedUpCapitalDescending()
        {
            var plan = _service.BuildPlan(new[]
            {
                new SalePlanInput(1, "Small", 1, StockQuantity: 10, UnitPrice: 100m, UnitCost: 50m, new List<DailySale>()),
                new SalePlanInput(2, "Big", 1, StockQuantity: 100, UnitPrice: 1000m, UnitCost: 800m, new List<DailySale>())
            }, Today);

            Assert.Equal(2, plan.Count);
            Assert.Equal(2, plan[0].ProductId);
        }
    }
}
