using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    /// <summary>
    /// End-to-end "real shop data" scenarios (Myanmar kyat amounts, realistic
    /// volumes) with every expected number verified by hand, added during the
    /// 2026-12 full QA pass. These guard the AI/forecast arithmetic against
    /// silent drift: if a formula changes, the hand-computed values here fail.
    /// </summary>
    public class RealDataScenarioTests
    {
        private static readonly DateTime Today = new(2026, 12, 22);

        private static List<DailySale> History(Func<int, int> qtyForDaysAgo)
            => Enumerable.Range(0, 28)
                .Select(daysAgo => new DailySale(Today.AddDays(-daysAgo), qtyForDaysAgo(daysAgo)))
                .Where(s => s.Quantity > 0)
                .ToList();

        [Fact]
        public void Forecast_SteadySeller_HandComputedReorder()
        {
            // 10/day for 28 days, 70 in stock, lead 7 + cover 14.
            // avg = weighted = forecast = 10; stockout = 70/10 = 7 days;
            // reorder point = 10*7 = 70 (stock <= point, so reorder);
            // target = 10*21 = 210; suggested = 210 - 70 = 140.
            var result = new DemandForecastService().Forecast(
                new ForecastInput(1, "Coca-Cola 330ml", 70, null, History(_ => 10)), Today);

            Assert.Equal(10m, result.AverageDailySales);
            Assert.Equal(10m, result.ForecastDailySales);
            Assert.Equal(7, result.DaysUntilStockout);
            Assert.True(result.NeedsReorder);
            Assert.Equal(140, result.SuggestedReorderQuantity);
            Assert.False(result.IsSlowMoving);
        }

        [Fact]
        public void Forecast_RisingTrend_ClampedAndHandComputed()
        {
            // Previous 21 days: 5/day. Last 7 days: 15/day. Stock 140.
            // plain avg = (21*5 + 7*15)/28 = 210/28 = 7.5
            // weighted = (5*(1+..+21) + 15*(22+..+28)) / (1+..+28)
            //          = (5*231 + 15*175) / 406 = 3780/406 = 9.3103...
            // trend = 15/5 = 3, clamped to 1.5
            // forecast = 9.3103... * 1.5 = 13.9655 (4dp)
            // stockout = floor(140 / 13.9655) = 10
            // reorder point = ceil(13.9655*7) = 98; stock 140 > 98, no reorder.
            var result = new DemandForecastService().Forecast(
                new ForecastInput(2, "Instant Noodles", 140, null,
                    History(daysAgo => daysAgo < 7 ? 15 : 5)), Today);

            Assert.Equal(7.5m, result.AverageDailySales);
            Assert.Equal(13.9655m, result.ForecastDailySales);
            Assert.Equal(10, result.DaysUntilStockout);
            Assert.False(result.NeedsReorder);
            Assert.Equal(0, result.SuggestedReorderQuantity);
        }

        [Fact]
        public void Forecast_DeadStock_IsSlowMovingWithNoStockoutDate()
        {
            var result = new DemandForecastService().Forecast(
                new ForecastInput(3, "Old Phone Case", 50, null, new List<DailySale>()), Today);

            Assert.Equal(0m, result.ForecastDailySales);
            Assert.Null(result.DaysUntilStockout);
            Assert.True(result.IsSlowMoving);
            Assert.False(result.NeedsReorder);
        }

        [Fact]
        public void SalePlan_DeadStock_MarginCapAndBundle_HandComputed()
        {
            // Dead stock: price 10,000, cost 8,000, 50 units, no sales.
            // Clearance tier is 25%, but the margin floor is 8,000*1.05 = 8,400,
            // so the discount is capped at (1 - 8400/10000)*100 = 16%.
            // Promo price = 8,400. Tied-up capital = 50 * 8,000 = 400,000.
            // Bundle partner = same-category best seller.
            var inputs = new[]
            {
                new SalePlanInput(10, "Dead Stock Item", 5, 50, 10_000m, 8_000m, new List<DailySale>()),
                new SalePlanInput(11, "Best Seller", 5, 100, 2_000m, 1_200m, History(_ => 20)),
                new SalePlanInput(12, "Healthy Item", 9, 30, 5_000m, 3_000m, History(_ => 5)),
            };

            var plan = new SalePlanService(new DemandForecastService()).BuildPlan(inputs, Today);

            var suggestion = Assert.Single(plan);
            Assert.Equal(10, suggestion.ProductId);
            Assert.Equal(SalePlanAction.ClearanceDiscount, suggestion.Action);
            Assert.Equal(16m, suggestion.SuggestedDiscountPercent);
            Assert.Equal(8_400m, suggestion.PromoPrice);
            Assert.Equal(400_000m, suggestion.TiedUpCapital);
            Assert.Equal(11, suggestion.BundleWithProductId);
        }

        [Fact]
        public void Anomaly_RealisticDay_FlagsOnlyTheBadRecords()
        {
            var day = new DateTime(2026, 12, 22, 10, 0, 0);
            var sales = new[]
            {
                // Normal sales.
                new AnomalySaleInput(1, "INV-001", 7, day, 50_000m, 0m, 50_000m, "Completed"),
                new AnomalySaleInput(2, "INV-002", 7, day.AddHours(1), 30_000m, 1_500m, 28_500m, "Completed"),
                // 40% discount: above the 30% limit.
                new AnomalySaleInput(3, "INV-003", 7, day.AddHours(2), 100_000m, 40_000m, 60_000m, "Completed"),
                // Duplicate invoice number.
                new AnomalySaleInput(4, "INV-002", 8, day.AddHours(3), 20_000m, 0m, 20_000m, "Completed"),
                // After-hours sale at 02:30.
                new AnomalySaleInput(5, "INV-005", 8, day.AddHours(-7.5), 15_000m, 0m, 15_000m, "Completed"),
            };
            var returns = new[]
            {
                // Refund larger than the original sale net (50,000).
                new AnomalyReturnInput(1, 1, 7, day.AddHours(4), 60_000m),
                // Normal partial return.
                new AnomalyReturnInput(2, 2, 7, day.AddHours(5), 10_000m),
            };

            var flags = new AnomalyDetectionService().Detect(sales, returns);

            Assert.Contains(flags, f => f.Rule == "HighDiscountRate" && f.SaleId == 3);
            Assert.Contains(flags, f => f.Rule == "DuplicateInvoiceNo");
            Assert.Contains(flags, f => f.Rule == "AfterHoursSale" && f.SaleId == 5);
            Assert.Contains(flags, f => f.Rule == "ReturnExceedsSale" && f.Severity == AnomalySeverity.High);
            Assert.DoesNotContain(flags, f => f.SaleId == 1 && f.Rule == "HighDiscountRate");
            // Highest severity first.
            Assert.Equal(AnomalySeverity.High, flags[0].Severity);
        }

        [Fact]
        public void Segmentation_RealisticShop_VipRegularNewChurnDormant()
        {
            CustomerSegmentInput C(int id, params (int DaysAgo, decimal Amount)[] purchases)
                => new(id, $"Customer{id}",
                    purchases.Select(p => new CustomerPurchase(Today.AddDays(-p.DaysAgo), p.Amount)).ToList());

            var inputs = new[]
            {
                // Whale: 1.2M kyat over 3 recent purchases.
                C(1, (5, 500_000m), (20, 400_000m), (40, 300_000m)),
                // Steady small buyer: 40k total.
                C(2, (5, 10_000m), (15, 10_000m), (25, 10_000m), (35, 10_000m)),
                // Brand new.
                C(3, (3, 15_000m)),
                // Repeat buyer gone quiet 90 days.
                C(4, (90, 50_000m), (120, 50_000m), (150, 50_000m)),
                // Long gone.
                C(5, (300, 20_000m)),
                C(6, (10, 12_000m), (30, 12_000m)),
                C(7, (8, 9_000m)),
                C(8, (12, 11_000m), (45, 11_000m)),
            };

            var results = new CustomerSegmentationService().Segment(inputs, Today)
                .ToDictionary(r => r.CustomerId, r => r.Segment);

            Assert.Equal(CustomerSegment.Vip, results[1]);
            Assert.Equal(CustomerSegment.Regular, results[2]);
            Assert.Equal(CustomerSegment.New, results[3]);
            Assert.Equal(CustomerSegment.ChurnRisk, results[4]);
            Assert.Equal(CustomerSegment.Dormant, results[5]);
        }
    }
}
