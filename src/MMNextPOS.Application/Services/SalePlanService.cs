using System;
using System.Collections.Generic;
using System.Linq;

namespace MMNextPOS.Application.Services
{
    public sealed record SalePlanInput(
        int ProductId,
        string ProductName,
        int? CategoryId,
        int StockQuantity,
        decimal UnitPrice,
        decimal? UnitCost,
        IReadOnlyList<DailySale> SalesHistory);

    public enum SalePlanAction
    {
        None,
        PromoteDiscount,
        BundleWithBestSeller,
        ClearanceDiscount
    }

    public sealed record SalePlanSuggestion(
        int ProductId,
        string ProductName,
        SalePlanAction Action,
        decimal SuggestedDiscountPercent,
        decimal PromoPrice,
        int? BundleWithProductId,
        string? BundleWithProductName,
        int? DaysOfCover,
        decimal TiedUpCapital,
        string Reason);

    public interface ISalePlanService
    {
        IReadOnlyList<SalePlanSuggestion> BuildPlan(IEnumerable<SalePlanInput> inputs, DateTime? asOf = null);
    }

    /// <summary>
    /// Rule-based product sale plan prototype, built on DemandForecastService.
    /// Finds slow-moving stock (no sales in the forecast window, or more than
    /// 90 days of cover), suggests a promo discount tiered by days of cover
    /// (capped so the promo price keeps a minimum margin over cost when cost
    /// is known), and pairs each slow product with a best seller from the same
    /// category (falling back to the overall best seller) for bundling.
    /// Deterministic and offline; IAiProvider may later explain the plan in
    /// Burmese but never changes the numbers.
    /// </summary>
    public sealed class SalePlanService : ISalePlanService
    {
        public const int SlowCoverDays = 90;
        public const int ClearanceCoverDays = 180;
        private const decimal MinMarginOverCost = 1.05m;

        private readonly IDemandForecastService _forecast;

        public SalePlanService(IDemandForecastService forecast)
        {
            _forecast = forecast ?? throw new ArgumentNullException(nameof(forecast));
        }

        public IReadOnlyList<SalePlanSuggestion> BuildPlan(IEnumerable<SalePlanInput> inputs, DateTime? asOf = null)
        {
            ArgumentNullException.ThrowIfNull(inputs);
            // Duplicate product rows would crash the forecast dictionary;
            // keep the first occurrence of each product.
            var items = inputs.GroupBy(i => i.ProductId).Select(g => g.First()).ToList();
            var forecasts = items.ToDictionary(
                i => i.ProductId,
                i => _forecast.Forecast(
                    new ForecastInput(i.ProductId, i.ProductName, i.StockQuantity, null, i.SalesHistory),
                    asOf));

            // Best seller per category + overall, by forecast daily sales.
            var sellers = items
                .Where(i => forecasts[i.ProductId].ForecastDailySales > 0)
                .OrderByDescending(i => forecasts[i.ProductId].ForecastDailySales)
                .ToList();
            var bestOverall = sellers.FirstOrDefault();

            var suggestions = new List<SalePlanSuggestion>();
            foreach (var item in items)
            {
                if (item.StockQuantity <= 0) continue;
                var f = forecasts[item.ProductId];
                int? daysOfCover = f.ForecastDailySales > 0
                    ? (int)Math.Min(int.MaxValue, Math.Floor(item.StockQuantity / f.ForecastDailySales))
                    : null;
                var slow = f.IsSlowMoving || (daysOfCover.HasValue && daysOfCover.Value > SlowCoverDays);
                if (!slow) continue;

                var clearance = f.IsSlowMoving
                    || (daysOfCover.HasValue && daysOfCover.Value > ClearanceCoverDays);
                var discount = clearance ? 25m : 15m;
                discount = CapDiscountForMargin(item, discount);
                var promoPrice = Math.Round(item.UnitPrice * (1 - discount / 100m), 2, MidpointRounding.ToEven);

                var bundlePartner = sellers.FirstOrDefault(s =>
                        s.ProductId != item.ProductId && item.CategoryId.HasValue && s.CategoryId == item.CategoryId)
                    ?? (bestOverall != null && bestOverall.ProductId != item.ProductId ? bestOverall : null);

                var action = clearance
                    ? SalePlanAction.ClearanceDiscount
                    : bundlePartner != null
                        ? SalePlanAction.BundleWithBestSeller
                        : SalePlanAction.PromoteDiscount;

                var reason = f.IsSlowMoving
                    ? $"No sales in last {DemandForecastService.WindowDays} days, {item.StockQuantity} units in stock."
                    : $"{daysOfCover} days of cover at current sales rate, {item.StockQuantity} units in stock.";

                suggestions.Add(new SalePlanSuggestion(
                    item.ProductId,
                    item.ProductName,
                    action,
                    discount,
                    promoPrice,
                    bundlePartner?.ProductId,
                    bundlePartner?.ProductName,
                    daysOfCover,
                    Math.Round(item.StockQuantity * Math.Max(0m, item.UnitCost ?? item.UnitPrice), 2, MidpointRounding.ToEven),
                    reason));
            }

            return suggestions
                .OrderByDescending(s => s.TiedUpCapital)
                .ToList();
        }

        private static decimal CapDiscountForMargin(SalePlanInput item, decimal discountPercent)
        {
            if (!item.UnitCost.HasValue || item.UnitCost.Value <= 0 || item.UnitPrice <= 0)
                return discountPercent;
            var floorPrice = item.UnitCost.Value * MinMarginOverCost;
            if (floorPrice >= item.UnitPrice) return 0m;
            var maxDiscount = (1 - floorPrice / item.UnitPrice) * 100m;
            return Math.Round(Math.Min(discountPercent, maxDiscount), 2, MidpointRounding.ToEven);
        }
    }
}
