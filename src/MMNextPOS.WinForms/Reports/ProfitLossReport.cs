using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Profit & Loss Statement Report - shows revenue, COGS, gross profit, expenses, net profit.
    /// </summary>
    public class ProfitLossReport : TableReportBase
    {
        private List<StarProfitLossReport> _plReports = new();

        public ProfitLossReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Profit & Loss Statement",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Total Revenue", 1.2f, ReportTextAlign.Right),
                new TableColumn("% of Revenue", 1f, ReportTextAlign.Left)
            }))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        /// <summary>
        /// Populates the report with P&L data.
        /// </summary>
        public async Task PopulateAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _plReports = (await _reportService!.GetProfitLossReportsAsync(locationId, fromDate, toDate, cancellationToken)).ToList();

            if (!_plReports.Any())
                return;

            var report = _plReports.First(); // Aggregate or use first for period

            // Update header
            AddParameterLine($"Period: {FormatDate(fromDate)} to {FormatDate(toDate)}");

            var location = await _locationService!.GetByIdAsync(locationId, cancellationToken);
            AddParameterLine(location != null ? $"Location: {location.Name}" : $"Location ID: {locationId}");
            AddParameterLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

            // Update footer
            AddSummaryLine($"Total Revenue: {FormatCurrency(report.TotalRevenue)}");
            AddSummaryLine($"Cost of Goods Sold: {FormatCurrency(report.CostOfGoodsSold)}");

            var grossProfit = report.TotalRevenue - report.CostOfGoodsSold;
            AddSummaryLine($"Gross Profit: {FormatCurrency(grossProfit)}");

            var grossMargin = report.TotalRevenue > 0 ? (grossProfit / report.TotalRevenue) * 100 : 0;
            AddSummaryLine($"Gross Margin: {grossMargin:F2}%");

            AddSummaryLine($"Operating Expenses: {FormatCurrency(report.OperatingExpenses)}");

            var netProfit = grossProfit - report.OperatingExpenses;
            AddSummaryLine($"Net Profit: {FormatCurrency(netProfit)}");

            var netMargin = report.TotalRevenue > 0 ? (netProfit / report.TotalRevenue) * 100 : 0;
            AddSummaryLine($"Net Margin: {netMargin:F2}%");

            // Build detail rows for each location/report
            foreach (var pl in _plReports)
            {
                AddRow(pl.LocationId.ToString(), FormatCurrency(pl.TotalRevenue), ((pl.TotalRevenue > 0 ? pl.TotalRevenue / pl.TotalRevenue * 100 : 0).ToString("F2")) + "%");
            }
        }

        public async Task<byte[]> GenerateProfitLossAsync(
            int locationId,
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(locationId, fromDate, toDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
