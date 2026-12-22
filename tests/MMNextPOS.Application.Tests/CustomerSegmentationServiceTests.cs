using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class CustomerSegmentationServiceTests
    {
        private static readonly DateTime Today = new(2026, 12, 22);

        private static CustomerSegmentInput Customer(
            int id, params (int DaysAgo, decimal Amount)[] purchases)
            => new(id, $"Customer{id}",
                purchases.Select(p => new CustomerPurchase(Today.AddDays(-p.DaysAgo), p.Amount)).ToList());

        [Fact]
        public void Segment_TopSpenderRecentlyActive_IsVip()
        {
            var inputs = new[]
            {
                Customer(1, (5, 500_000m), (20, 400_000m), (40, 300_000m)),
                Customer(2, (5, 10_000m), (15, 10_000m), (25, 10_000m)),
                Customer(3, (5, 10_000m), (15, 10_000m)),
                Customer(4, (5, 10_000m)),
            };

            var results = new CustomerSegmentationService().Segment(inputs, Today);

            var vip = results.Single(r => r.CustomerId == 1);
            Assert.Equal(CustomerSegment.Vip, vip.Segment);
            Assert.Equal(3, vip.SuggestedLoyaltyPointsPerThousand);
            Assert.Equal(1_200_000m, vip.TotalSpend);
        }

        [Fact]
        public void Segment_RepeatBuyerGoneQuiet_IsChurnRisk()
        {
            var inputs = new[]
            {
                Customer(1, (90, 50_000m), (120, 50_000m), (150, 50_000m)),
            };

            var result = new CustomerSegmentationService().Segment(inputs, Today).Single();

            Assert.Equal(CustomerSegment.ChurnRisk, result.Segment);
            Assert.Equal(90, result.DaysSinceLastPurchase);
        }

        [Fact]
        public void Segment_FirstPurchaseRecent_IsNew()
        {
            var result = new CustomerSegmentationService()
                .Segment(new[] { Customer(1, (3, 20_000m)) }, Today).Single();

            Assert.Equal(CustomerSegment.New, result.Segment);
        }

        [Fact]
        public void Segment_NoPurchasesOrLongGone_IsDormant()
        {
            var inputs = new[]
            {
                new CustomerSegmentInput(1, "Never", new List<CustomerPurchase>()),
                Customer(2, (300, 10_000m)),
            };

            var results = new CustomerSegmentationService().Segment(inputs, Today);

            Assert.All(results, r => Assert.Equal(CustomerSegment.Dormant, r.Segment));
            Assert.Null(results[0].DaysSinceLastPurchase);
        }

        [Fact]
        public void Segment_SteadySmallBuyer_IsRegular()
        {
            var inputs = new[]
            {
                Customer(1, (5, 500_000m), (20, 400_000m), (40, 300_000m)),
                Customer(2, (5, 10_000m), (15, 10_000m), (25, 10_000m), (35, 10_000m)),
                Customer(3, (5, 10_000m)),
                Customer(4, (5, 10_000m)),
            };

            var results = new CustomerSegmentationService().Segment(inputs, Today);

            Assert.Equal(CustomerSegment.Regular,
                results.Single(r => r.CustomerId == 2).Segment);
        }

        [Fact]
        public void Segment_AllCustomersSpendTheSame_NobodyIsVip()
        {
            var inputs = Enumerable.Range(1, 8)
                .Select(id => Customer(id, (5, 10_000m), (15, 10_000m), (25, 10_000m)))
                .ToArray();

            var results = new CustomerSegmentationService().Segment(inputs, Today);

            Assert.All(results, r => Assert.Equal(CustomerSegment.Regular, r.Segment));
        }
    }
}
