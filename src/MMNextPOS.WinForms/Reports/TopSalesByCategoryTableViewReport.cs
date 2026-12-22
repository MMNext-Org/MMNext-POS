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
    /// Top Sales By Category Table View Report - categories ranked by sales in table format.
    /// </summary>
    public class TopSalesByCategoryTableViewReport : TableReportBase
    {
        public TopSalesByCategoryTableViewReport(ISalesService salesService)
            : base(new TableTemplate(
            "Top Sales By Category Table View",
            new[]
            {
                new TableColumn("Rank", 1f, ReportTextAlign.Center),
                new TableColumn("Category", 1f, ReportTextAlign.Left),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            // Sale model doesn't track CategoryId; group all under "General"
            var categorySales = allSales
                .GroupBy(s => "General")
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            int rank = 0;
            foreach (var group in categorySales)
            {
                rank++;
                var categorySalesList = group.ToList();
                var totalAmount = categorySalesList.Sum(s => s.TotalAmount);



                AddRow(rank.ToString(), group.Key, categorySalesList.Count.ToString(), FormatCurrency(totalAmount));

                grandAmount += totalAmount;
            }

            AddSummaryLine($"Total Categories: {rank}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, topCount, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
