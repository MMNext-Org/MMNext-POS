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
    /// Starman Profit and Loss Report (rptStarProfitAndLoss, T3) - multi-site P&L.
    /// </summary>
    public class StarmanProfitAndLossReport : TableReportBase
    {
        public StarmanProfitAndLossReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Profit and Loss Report",
            new[]
            {
                new TableColumn("From", 1f, ReportTextAlign.Center),
                new TableColumn("To", 1f, ReportTextAlign.Center),
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Revenue", 1f, ReportTextAlign.Right),
                new TableColumn("COGS", 1f, ReportTextAlign.Right),
                new TableColumn("Gross Profit", 1f, ReportTextAlign.Right),
                new TableColumn("Op. Expenses", 1f, ReportTextAlign.Right),
                new TableColumn("Net Profit", 1f, ReportTextAlign.Right)
            }, Landscape: true))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<StarProfitLossReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetProfitLossReportsAsync(location.Id, dateFrom, dateTo, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandNet = 0m;

            foreach (var row in allRows.OrderBy(r => r.FromDate))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);



                AddRow(row.FromDate.ToString("yyyy-MM-dd"), row.ToDate.ToString("yyyy-MM-dd"), location?.Name ?? $"Loc {row.LocationId}", FormatCurrency(row.TotalRevenue), FormatCurrency(row.CostOfGoodsSold), FormatCurrency(row.GrossProfit), FormatCurrency(row.OperatingExpenses), FormatCurrency(row.NetProfit));

                grandNet += row.NetProfit;
            }

            AddSummaryLine($"Total Net Profit: {FormatCurrency(grandNet)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
