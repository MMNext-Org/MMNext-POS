using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public sealed record StocktakeSummary(
        int LineCount, int CountedLines, int VarianceLines,
        decimal TotalVarianceValue, decimal ShrinkageValue, bool RequiresManagerApproval,
        IReadOnlyList<(int ProductId, int Delta)> Adjustments);

    public interface IStocktakeService
    {
        StocktakeSummary Summarize(IReadOnlyList<StocktakeLine> lines,
            decimal approvalValueThreshold = 50000m, decimal approvalPercentThreshold = 2m);
    }

    /// <summary>
    /// Stocktake (physical count) variance rules: uncounted lines block
    /// completion, shrinkage is valued at cost, and large variances need a
    /// manager before stock is adjusted — a cashier cannot quietly write off stock.
    /// </summary>
    public sealed class StocktakeService : IStocktakeService
    {
        public StocktakeSummary Summarize(IReadOnlyList<StocktakeLine> lines,
            decimal approvalValueThreshold = 50000m, decimal approvalPercentThreshold = 2m)
        {
            lines ??= Array.Empty<StocktakeLine>();
            var counted = lines.Where(l => l.CountedQuantity.HasValue).ToList();
            var varianceLines = counted.Where(l => l.VarianceQuantity != 0).ToList();
            var totalVariance = counted.Sum(l => l.VarianceValue);
            var shrinkage = counted.Where(l => l.VarianceValue < 0).Sum(l => -l.VarianceValue);
            var expectedValue = counted.Sum(l => l.ExpectedQuantity * l.UnitCost);
            var variancePercent = expectedValue > 0 ? Math.Abs(totalVariance) / expectedValue * 100m : 0m;
            var requiresApproval = Math.Abs(totalVariance) > approvalValueThreshold
                                   || variancePercent > approvalPercentThreshold;
            var adjustments = varianceLines
                .Select(l => (l.ProductId, l.VarianceQuantity)).ToList();
            return new StocktakeSummary(lines.Count, counted.Count, varianceLines.Count,
                Math.Round(totalVariance, 2, MidpointRounding.ToEven),
                Math.Round(shrinkage, 2, MidpointRounding.ToEven),
                requiresApproval, adjustments);
        }
    }
}
