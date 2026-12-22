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
    /// Starman Outstanding Supplier Report (rptStarOutstandingSupplier, T3) - multi-site AP.
    /// </summary>
    public class StarmanOutstandingSupplierReport : TableReportBase
    {
        public StarmanOutstandingSupplierReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Outstanding Supplier Report",
            new[]
            {
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Opening", 1f, ReportTextAlign.Right),
                new TableColumn("Debit", 1f, ReportTextAlign.Right),
                new TableColumn("Credit", 1f, ReportTextAlign.Right),
                new TableColumn("Closing", 1f, ReportTextAlign.Right)
            }))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<StarOutstandingReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetOutstandingReportsAsync(location.Id, asOfDate, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows.Where(r => string.Equals(r.PartyType, "Supplier", StringComparison.OrdinalIgnoreCase)));
            }

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            decimal grandBalance = 0m;

            foreach (var row in allRows.OrderBy(r => r.PartyName))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);



                AddRow(location?.Name ?? $"Loc {row.LocationId}", row.PartyName, FormatCurrency(row.OpeningBalance), FormatCurrency(row.TotalDebit), FormatCurrency(row.TotalCredit), FormatCurrency(row.ClosingBalance));

                grandBalance += row.ClosingBalance;
            }

            AddSummaryLine($"Total Suppliers: {allRows.Count}");
            AddSummaryLine($"Total Balance: {FormatCurrency(grandBalance)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
