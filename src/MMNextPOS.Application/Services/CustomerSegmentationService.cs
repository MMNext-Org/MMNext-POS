using System;
using System.Collections.Generic;
using System.Linq;

namespace MMNextPOS.Application.Services
{
    /// <summary>One completed purchase by a customer.</summary>
    public sealed record CustomerPurchase(DateTime Date, decimal Amount);

    public sealed record CustomerSegmentInput(
        int CustomerId,
        string CustomerName,
        IReadOnlyList<CustomerPurchase> Purchases);

    public enum CustomerSegment
    {
        /// <summary>High spend and recently active — protect and reward.</summary>
        Vip,
        /// <summary>Buys repeatedly and recently.</summary>
        Regular,
        /// <summary>First purchase within the last 30 days.</summary>
        New,
        /// <summary>Was a repeat buyer but has gone quiet — win-back candidate.</summary>
        ChurnRisk,
        /// <summary>No purchase for a long time / never bought.</summary>
        Dormant
    }

    public sealed record CustomerSegmentResult(
        int CustomerId,
        string CustomerName,
        CustomerSegment Segment,
        int PurchaseCount,
        decimal TotalSpend,
        decimal AverageBasket,
        int? DaysSinceLastPurchase,
        int SuggestedLoyaltyPointsPerThousand,
        string Insight);

    public interface ICustomerSegmentationService
    {
        IReadOnlyList<CustomerSegmentResult> Segment(
            IEnumerable<CustomerSegmentInput> inputs, DateTime? asOf = null);
    }

    /// <summary>
    /// Rule-based RFM-style customer segmentation prototype (recency,
    /// frequency, monetary), deterministic and offline like the forecast
    /// and sale-plan services. VIP is relative: top-quartile spend among
    /// the supplied customers AND active within 60 days, so a small shop
    /// and a big shop both get a sensible VIP set. Churn risk needs a
    /// real history (3+ purchases) gone quiet for 60+ days, so one-off
    /// buyers are Dormant, not churn. Loyalty points are a suggestion
    /// only — no points are issued here. IAiProvider may later explain
    /// these results in Burmese but never changes the numbers.
    /// </summary>
    public sealed class CustomerSegmentationService : ICustomerSegmentationService
    {
        public const int VipRecencyDays = 60;
        public const int NewCustomerDays = 30;
        public const int ChurnQuietDays = 60;
        public const int DormantDays = 180;

        public IReadOnlyList<CustomerSegmentResult> Segment(
            IEnumerable<CustomerSegmentInput> inputs, DateTime? asOf = null)
        {
            ArgumentNullException.ThrowIfNull(inputs);
            var today = (asOf ?? DateTime.Today).Date;
            var list = inputs.ToList();

            // VIP spend threshold: 75th percentile of total spend among
            // customers who have bought at least once.
            var spends = list
                .Select(c => c.Purchases.Sum(p => p.Amount))
                .Where(s => s > 0m)
                .OrderBy(s => s)
                .ToList();
            // First index of the top quartile: for 4 customers that is
            // index 3 (only the top spender), not index 2.
            var vipThreshold = spends.Count == 0
                ? decimal.MaxValue
                : spends[Math.Min(spends.Count - 1, (int)Math.Floor(spends.Count * 0.75))];
            // Guard against ties: if everyone spends the same, nobody is
            // a top-quartile spender in any meaningful sense.
            var medianSpend = spends.Count == 0
                ? decimal.MaxValue
                : spends[spends.Count / 2];

            return list.Select(c => Classify(c, today, vipThreshold, medianSpend)).ToList();
        }

        private static CustomerSegmentResult Classify(
            CustomerSegmentInput input, DateTime today, decimal vipThreshold, decimal medianSpend)
        {
            var purchases = input.Purchases
                .Where(p => p.Date.Date <= today)
                .OrderBy(p => p.Date)
                .ToList();
            var count = purchases.Count;
            var total = purchases.Sum(p => p.Amount);
            var average = count == 0 ? 0m : total / count;
            int? daysSinceLast = count == 0
                ? null
                : (today - purchases[^1].Date.Date).Days;
            var firstPurchaseDaysAgo = count == 0
                ? (int?)null
                : (today - purchases[0].Date.Date).Days;

            CustomerSegment segment;
            int points;
            string insight;

            if (count == 0 || daysSinceLast > DormantDays)
            {
                segment = CustomerSegment.Dormant;
                points = 1;
                insight = count == 0
                    ? "No purchases yet; do not spend loyalty budget until first sale."
                    : $"Last bought {daysSinceLast} days ago; treat as lost unless a win-back offer is cheap.";
            }
            else if (total >= vipThreshold && total > medianSpend && daysSinceLast <= VipRecencyDays && count >= 3)
            {
                segment = CustomerSegment.Vip;
                points = 3;
                insight = "Top-quartile spender, recently active. Highest loyalty tier; personal offers, early access to promos.";
            }
            else if (count >= 3 && daysSinceLast > ChurnQuietDays)
            {
                segment = CustomerSegment.ChurnRisk;
                points = 2;
                insight = $"Repeat buyer quiet for {daysSinceLast} days. Win-back offer now, before the gap becomes permanent.";
            }
            else if (firstPurchaseDaysAgo <= NewCustomerDays && count <= 2)
            {
                segment = CustomerSegment.New;
                points = 2;
                insight = "New customer. A second-purchase incentive now is the cheapest way to make them regular.";
            }
            else
            {
                segment = CustomerSegment.Regular;
                points = 1;
                insight = "Steady buyer. Standard loyalty points; bundle offers to lift basket size.";
            }

            return new CustomerSegmentResult(
                input.CustomerId, input.CustomerName, segment, count, total,
                Math.Round(average, 2, MidpointRounding.ToEven),
                daysSinceLast, points, insight);
        }
    }
}
