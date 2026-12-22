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
    /// Top Sales By Customer Table View Report - customers ranked by sales in table format.
    /// </summary>
    public class TopSalesByCustomerTableViewReport : TableReportBase
    {
        public TopSalesByCustomerTableViewReport(ISalesService salesService, ICustomerService customerService)
            : base(new TableTemplate(
            "Top Sales By Customer Table View",
            new[]
            {
                new TableColumn("Rank", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var customerTotals = allSales
                .GroupBy(s => s.CustomerId)
                .Select(g => new
                {
                    CustomerId = g.Key,
                    SaleCount = g.Count(),
                    TotalAmount = g.Sum(s => s.TotalAmount)
                })
                .OrderByDescending(x => x.TotalAmount)
                .Take(topCount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            int rank = 0;
            foreach (var item in customerTotals)
            {
                rank++;
                var customer = await _customerService!.GetByIdAsync(item.CustomerId, cancellationToken);



                AddRow(rank.ToString(), customer?.Name ?? $"Customer #{item.CustomerId}", item.SaleCount.ToString(), FormatCurrency(item.TotalAmount));

                grandAmount += item.TotalAmount;
            }

            AddSummaryLine($"Total Customers: {rank}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, topCount, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
