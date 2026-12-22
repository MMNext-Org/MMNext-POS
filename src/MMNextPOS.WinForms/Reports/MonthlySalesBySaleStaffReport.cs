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
    /// Monthly Sales By Sale Staff Report - monthly sales summary (staff tracking not yet implemented on Sale).
    /// </summary>
    public class MonthlySalesBySaleStaffReport : TableReportBase
    {
        public MonthlySalesBySaleStaffReport(ISalesService salesService)
            : base(new TableTemplate(
            "Monthly Sales By Sale Staff Report",
            new[]
            {
                new TableColumn("Month", 1f, ReportTextAlign.Center),
                new TableColumn("Staff", 1f, ReportTextAlign.Left),
                new TableColumn("Sales Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var monthly = allSales
                .GroupBy(s => new DateTime(s.SaleDate.Year, s.SaleDate.Month, 1))
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            foreach (var group in monthly)
            {
                var monthSales = group.ToList();
                var totalAmount = monthSales.Sum(s => s.TotalAmount);



                AddRow(group.Key.ToString("yyyy-MM"), "All Staff", monthSales.Count.ToString(), FormatCurrency(totalAmount));

                grandAmount += totalAmount;
            }

            AddSummaryLine($"Total Months: {monthly.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
