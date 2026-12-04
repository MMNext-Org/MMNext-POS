using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public sealed record CashFlowSummary(
        decimal OpeningBalance,
        decimal TotalSales,
        decimal TotalPurchases,
        decimal TotalExpenses,
        decimal TotalCollections,
        decimal TotalPayments,
        decimal ClosingBalance,
        decimal NetCashFlow);

    /// <summary>
    /// Calculates period totals from the daily cash flow report rows.
    /// </summary>
    public static class CashFlowSummaryCalculator
    {
        public static CashFlowSummary Calculate(IEnumerable<StarCashFlowReport> reports)
        {
            ArgumentNullException.ThrowIfNull(reports);

            var reportRows = reports
                .OrderBy(report => report.ReportDate)
                .ToList();

            if (reportRows.Count == 0)
            {
                return new CashFlowSummary(0m, 0m, 0m, 0m, 0m, 0m, 0m, 0m);
            }

            var firstReport = reportRows[0];
            var lastReport = reportRows[^1];

            return new CashFlowSummary(
                firstReport.OpeningBalance,
                reportRows.Sum(report => report.TotalSales),
                reportRows.Sum(report => report.TotalPurchases),
                reportRows.Sum(report => report.TotalExpenses),
                reportRows.Sum(report => report.TotalCollections),
                reportRows.Sum(report => report.TotalPayments),
                lastReport.ClosingBalance,
                lastReport.ClosingBalance - firstReport.OpeningBalance);
        }
    }
}
