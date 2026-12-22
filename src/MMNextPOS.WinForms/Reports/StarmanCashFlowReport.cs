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
    /// Starman Cash Flow Report (rptStarCashFlow, T3) - multi-site daily cash flow.
    /// </summary>
    public class StarmanCashFlowReport : TableReportBase
    {
        public StarmanCashFlowReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Cash Flow Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Opening", 1f, ReportTextAlign.Right),
                new TableColumn("Sales", 1f, ReportTextAlign.Right),
                new TableColumn("Collections", 1f, ReportTextAlign.Right),
                new TableColumn("Payments", 1f, ReportTextAlign.Right),
                new TableColumn("Expenses", 1f, ReportTextAlign.Right),
                new TableColumn("Closing", 1f, ReportTextAlign.Right)
            }, Landscape: true))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<StarCashFlowReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetCashFlowReportsAsync(location.Id, dateFrom, dateTo, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandOpening = 0m;
            decimal grandClosing = 0m;

            foreach (var row in allRows.OrderBy(r => r.ReportDate))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);



                AddRow(row.ReportDate.ToString("yyyy-MM-dd"), location?.Name ?? $"Loc {row.LocationId}", FormatCurrency(row.OpeningBalance), FormatCurrency(row.TotalSales), FormatCurrency(row.TotalCollections), FormatCurrency(row.TotalPayments), FormatCurrency(row.TotalExpenses), FormatCurrency(row.ClosingBalance));

                grandOpening += row.OpeningBalance;
                grandClosing += row.ClosingBalance;
            }

            AddSummaryLine($"Total Opening: {FormatCurrency(grandOpening)}");
            AddSummaryLine($"Total Closing: {FormatCurrency(grandClosing)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
