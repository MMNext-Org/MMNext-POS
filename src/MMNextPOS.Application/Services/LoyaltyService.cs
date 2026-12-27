using System;

namespace MMNextPOS.Application.Services
{
    public sealed record LoyaltyRedemption(bool IsValid, int PointsUsed, decimal ValueAmount, string? Error);

    public interface ILoyaltyService
    {
        int EarnPoints(decimal netAmount, decimal kyatPerPoint = 1000m, decimal multiplier = 1m);
        LoyaltyRedemption Redeem(int balancePoints, int requestedPoints, decimal billTotal,
            decimal kyatPerPointValue = 10m, decimal maxBillPercent = 20m, int minimumPoints = 100);
        DateTime ExpiryFor(DateTime earnedAt, int validMonths = 12);
    }

    /// <summary>
    /// Loyalty points actually issued/redeemed (previously only a suggestion in
    /// segmentation). Earn on net paid amount; redemption is capped as a share
    /// of the bill so points never zero-out a sale by accident.
    /// </summary>
    public sealed class LoyaltyService : ILoyaltyService
    {
        public int EarnPoints(decimal netAmount, decimal kyatPerPoint = 1000m, decimal multiplier = 1m)
        {
            if (netAmount <= 0 || kyatPerPoint <= 0 || multiplier <= 0) return 0;
            return (int)Math.Floor(netAmount / kyatPerPoint * multiplier);
        }

        public LoyaltyRedemption Redeem(int balancePoints, int requestedPoints, decimal billTotal,
            decimal kyatPerPointValue = 10m, decimal maxBillPercent = 20m, int minimumPoints = 100)
        {
            if (requestedPoints < minimumPoints)
                return new(false, 0, 0m, $"Minimum redemption is {minimumPoints} points.");
            if (requestedPoints > balancePoints)
                return new(false, 0, 0m, "Not enough points balance.");
            if (billTotal <= 0 || kyatPerPointValue <= 0)
                return new(false, 0, 0m, "Bill total must be positive.");
            var maxValue = billTotal * maxBillPercent / 100m;
            var maxPoints = (int)Math.Floor(maxValue / kyatPerPointValue);
            var used = Math.Min(requestedPoints, maxPoints);
            if (used < minimumPoints)
                return new(false, 0, 0m, "Bill is too small to redeem the minimum points.");
            return new(true, used, Math.Round(used * kyatPerPointValue, 2, MidpointRounding.ToEven), null);
        }

        public DateTime ExpiryFor(DateTime earnedAt, int validMonths = 12)
            => earnedAt.AddMonths(Math.Max(1, validMonths));
    }
}
