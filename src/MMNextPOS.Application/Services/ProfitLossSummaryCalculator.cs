using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public sealed record ProfitLossSummary(
        decimal TotalRevenue,
        decimal CostOfGoodsSold,
        decimal GrossProfit,
        decimal GrossMarginPercent,
        decimal OperatingExpenses,
        decimal NetProfit,
        decimal NetMarginPercent);

    /// <summary>
    /// Calculates reconciled summary values for persisted profit-and-loss report rows.
    /// </summary>
    public static class ProfitLossSummaryCalculator
    {
        public static ProfitLossSummary Calculate(IEnumerable<StarProfitLossReport> reports)
        {
            ArgumentNullException.ThrowIfNull(reports);

            var reportRows = reports.ToList();
            var totalRevenue = reportRows.Sum(report => report.TotalRevenue);
            var costOfGoodsSold = reportRows.Sum(report => report.CostOfGoodsSold);
            var grossProfit = totalRevenue - costOfGoodsSold;
            var operatingExpenses = reportRows.Sum(report => report.OperatingExpenses);
            var netProfit = grossProfit - operatingExpenses;

            return new ProfitLossSummary(
                totalRevenue,
                costOfGoodsSold,
                grossProfit,
                CalculatePercent(grossProfit, totalRevenue),
                operatingExpenses,
                netProfit,
                CalculatePercent(netProfit, totalRevenue));
        }

        public static decimal CalculateRevenueSharePercent(decimal locationRevenue, decimal totalRevenue)
        {
            return CalculatePercent(locationRevenue, totalRevenue);
        }

        private static decimal CalculatePercent(decimal amount, decimal denominator)
        {
            return denominator == 0m ? 0m : amount / denominator * 100m;
        }
    }
}
