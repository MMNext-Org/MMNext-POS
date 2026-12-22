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
    /// Starman Stock Reorder Report (rptStarStockReorder, T3) - products below reorder level.
    /// </summary>
    public class StarmanStockReorderReport : TableReportBase
    {
        public StarmanStockReorderReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Stock Reorder Report",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Current Stock", 1f, ReportTextAlign.Center),
                new TableColumn("Reorder Level", 1f, ReportTextAlign.Center),
                new TableColumn("Reorder Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Days of Stock", 1f, ReportTextAlign.Center)
            }))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<MMNextPOS.Domain.Models.StarReorderReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetReorderReportsAsync(location.Id, asOfDate, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
            }

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            foreach (var row in allRows.OrderBy(r => r.ProductName))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);



                AddRow(location?.Name ?? $"Loc {row.LocationId}", row.ProductName, row.CurrentStock.ToString(), row.ReorderLevel.ToString(), row.ReorderQuantity.ToString(), row.SupplierName, row.DaysOfStock.ToString());
            }

            AddSummaryLine($"Total Products: {allRows.Count}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
