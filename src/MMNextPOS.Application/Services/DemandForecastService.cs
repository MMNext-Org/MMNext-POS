using System;
using System.Collections.Generic;
using System.Linq;

namespace MMNextPOS.Application.Services
{
    /// <summary>One day of sold quantity for a product.</summary>
    public sealed record DailySale(DateTime Date, int Quantity);

    public sealed record ForecastInput(
        int ProductId,
        string ProductName,
        int StockQuantity,
        int? ReorderPoint,
        IReadOnlyList<DailySale> SalesHistory,
        int LeadTimeDays = 7,
        int CoverDays = 14);

    public sealed record ForecastResult(
        int ProductId,
        string ProductName,
        decimal AverageDailySales,
        decimal ForecastDailySales,
        int? DaysUntilStockout,
        int SuggestedReorderQuantity,
        bool NeedsReorder,
        bool IsSlowMoving);

    public interface IDemandForecastService
    {
        ForecastResult Forecast(ForecastInput input, DateTime? asOf = null);
        IReadOnlyList<ForecastResult> ForecastAll(IEnumerable<ForecastInput> inputs, DateTime? asOf = null);
    }

    /// <summary>
    /// Rule-based demand forecast prototype: weighted moving average over the
    /// last 28 days (recent days weigh more), trend from last 7 vs previous
    /// 21 days clamped to +/-50%. Deterministic and offline; IAiProvider may
    /// later explain these results but never replaces the arithmetic.
    /// </summary>
    public sealed class DemandForecastService : IDemandForecastService
    {
        public const int WindowDays = 28;

        public ForecastResult Forecast(ForecastInput input, DateTime? asOf = null)
        {
            ArgumentNullException.ThrowIfNull(input);
            var today = (asOf ?? DateTime.Today).Date;
            var byDay = input.SalesHistory
                .Where(s => s.Date.Date <= today && s.Date.Date > today.AddDays(-WindowDays))
                .GroupBy(s => s.Date.Date)
                .ToDictionary(g => g.Key, g => g.Sum(s => s.Quantity));

            // Weighted moving average: weight grows linearly with recency.
            decimal weightedSum = 0, weightTotal = 0, plainSum = 0;
            for (var i = 0; i < WindowDays; i++)
            {
                var day = today.AddDays(-(WindowDays - 1 - i));
                var qty = byDay.TryGetValue(day, out var q) ? q : 0;
                var weight = i + 1;
                weightedSum += qty * weight;
                weightTotal += weight;
                plainSum += qty;
            }

            var averageDaily = plainSum / WindowDays;
            var weightedDaily = weightTotal == 0 ? 0 : weightedSum / weightTotal;

            // Trend: last 7 days vs the 21 days before, clamped.
            decimal last7 = 0, prev21 = 0;
            for (var i = 0; i < WindowDays; i++)
            {
                var day = today.AddDays(-(WindowDays - 1 - i));
                var qty = byDay.TryGetValue(day, out var q) ? q : 0;
                if (i >= WindowDays - 7) last7 += qty; else prev21 += qty;
            }
            var trend = 1m;
            if (prev21 > 0)
            {
                trend = Math.Clamp((last7 / 7m) / (prev21 / 21m), 0.5m, 1.5m);
            }
            else if (last7 > 0)
            {
                trend = 1.5m;
            }

            var forecastDaily = Math.Round(weightedDaily * trend, 4);
            int? daysUntilStockout = forecastDaily > 0
                ? (int)Math.Min(int.MaxValue, Math.Floor(Math.Max(0, input.StockQuantity) / forecastDaily))
                : null;

            var targetStock = (int)Math.Ceiling(forecastDaily * (input.LeadTimeDays + input.CoverDays));
            var reorderPoint = input.ReorderPoint
                ?? (int)Math.Ceiling(forecastDaily * input.LeadTimeDays);
            var needsReorder = forecastDaily > 0 && input.StockQuantity <= reorderPoint;
            var suggested = needsReorder ? Math.Max(0, targetStock - input.StockQuantity) : 0;
            var isSlowMoving = input.StockQuantity > 0 && plainSum == 0;

            return new ForecastResult(
                input.ProductId, input.ProductName,
                Math.Round(averageDaily, 4), forecastDaily,
                daysUntilStockout, suggested, needsReorder, isSlowMoving);
        }

        public IReadOnlyList<ForecastResult> ForecastAll(IEnumerable<ForecastInput> inputs, DateTime? asOf = null)
            => inputs.Select(i => Forecast(i, asOf))
                     .OrderByDescending(r => r.NeedsReorder)
                     .ThenBy(r => r.DaysUntilStockout ?? int.MaxValue)
                     .ToList();
    }
}
