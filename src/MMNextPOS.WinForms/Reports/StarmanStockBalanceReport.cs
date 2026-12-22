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
    /// Starman Stock Balance Report (rptStarStockBalance, T3) - multi-site stock balance.
    /// </summary>
    public class StarmanStockBalanceReport : TableReportBase
    {
        public StarmanStockBalanceReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Stock Balance Report",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("On Hand", 1f, ReportTextAlign.Center),
                new TableColumn("Reserved", 1f, ReportTextAlign.Center),
                new TableColumn("Available", 1f, ReportTextAlign.Center),
                new TableColumn("Unit Cost", 1.2f, ReportTextAlign.Right),
                new TableColumn("Total Value", 1.2f, ReportTextAlign.Right)
            }))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<StarStockBalanceReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetStockBalanceReportsAsync(location.Id, asOfDate, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
            }

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            int totalProducts = 0;
            decimal grandValue = 0m;

            foreach (var row in allRows.OrderBy(r => r.ProductName))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);



                AddRow(location?.Name ?? $"Loc {row.LocationId}", row.ProductName, row.QuantityOnHand.ToString(), row.QuantityReserved.ToString(), row.QuantityAvailable.ToString(), FormatCurrency(row.UnitCost), FormatCurrency(row.TotalValue));

                totalProducts++;
                grandValue += row.TotalValue;
            }

            AddSummaryLine($"Total Products: {totalProducts}");
            AddSummaryLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
