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
    /// Comparison Sales by Sale Staff Report - staff performance comparison.
    /// </summary>
    public class ComparisonSalesBySaleStaffReport : TableReportBase
    {
        public ComparisonSalesBySaleStaffReport(ISalesService salesService, ICustomerService customerService)
            : base(new TableTemplate(
            "Comparison Sales by Sale Staff",
            new[]
            {
                new TableColumn("Staff", 1f, ReportTextAlign.Left),
                new TableColumn("Transactions", 1f, ReportTextAlign.Left),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Avg per Sale", 1f, ReportTextAlign.Left)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            // Aggregate by staff (using CreatedByUserId or similar field)
            var staffAggregates = new Dictionary<string, (string Name, int Transactions, decimal Amount)>();

            foreach (var sale in sales)
            {
                var staffKey = sale.CreatedBy.HasValue ? sale.CreatedBy.Value.ToString() : "Unknown";
                var staffName = staffKey;

                if (staffAggregates.ContainsKey(staffKey))
                {
                    var existing = staffAggregates[staffKey];
                    staffAggregates[staffKey] = (existing.Name, existing.Transactions + 1, existing.Amount + sale.TotalAmount);
                }
                else
                {
                    staffAggregates[staffKey] = (staffName, 1, sale.TotalAmount);
                }
            }

            var sortedItems = staffAggregates.OrderByDescending(kv => kv.Value.Amount).ToList();


            AddSummaryLine($"Total Staff: {sortedItems.Count}");
            AddSummaryLine($"Grand Total: {FormatCurrency(sortedItems.Sum(i => i.Value.Amount))}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
