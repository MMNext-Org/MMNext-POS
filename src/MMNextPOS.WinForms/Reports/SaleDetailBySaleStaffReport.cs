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
    /// Sale Detail By Sale Staff Report - sales detail grouped by staff.
    /// </summary>
    public class SaleDetailBySaleStaffReport : TableReportBase
    {
        public SaleDetailBySaleStaffReport(ISalesService salesService)
            : base(new TableTemplate(
            "Sale Detail By Sale Staff Report",
            new[]
            {
                new TableColumn("Staff", 1f, ReportTextAlign.Left),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Avg Sale", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            // Sale model doesn't track staff; group all sales under "All Staff"
            var staffSales = allSales
                .GroupBy(s => "All Staff")
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            foreach (var group in staffSales)
            {
                var staffSalesList = group.ToList();
                var totalAmount = staffSalesList.Sum(s => s.TotalAmount);



                AddRow(group.Key, staffSalesList.Count.ToString(), FormatCurrency(totalAmount), FormatCurrency(staffSalesList.Count > 0 ? totalAmount / staffSalesList.Count : 0));

                grandAmount += totalAmount;
            }

            AddSummaryLine($"Total Staff: {staffSales.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
