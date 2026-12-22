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
    /// Monthly Sales Profit Report - monthly profit summary.
    /// </summary>
    public class MonthlySalesProfitReport : TableReportBase
    {
        public MonthlySalesProfitReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Monthly Sales Profit Report",
            new[]
            {
                new TableColumn("Month", 1f, ReportTextAlign.Center),
                new TableColumn("Sales", 1f, ReportTextAlign.Right),
                new TableColumn("Cost", 1.2f, ReportTextAlign.Right),
                new TableColumn("Profit", 1f, ReportTextAlign.Right),
                new TableColumn("Margin %", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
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


            decimal grandProfit = 0m;

            foreach (var group in monthly)
            {
                var monthSales = group.ToList();
                var totalSales = monthSales.Sum(s => s.TotalAmount);

                // Approximate cost using product unit cost (fallback to 0 if unknown)
                decimal monthCost = 0m;
                foreach (var sale in monthSales)
                {
                    var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                    foreach (var detail in details)
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        monthCost += product?.Price * detail.Quantity ?? 0;
                    }
                }

                var profit = totalSales - monthCost;
                var margin = totalSales > 0 ? (profit / totalSales) * 100 : 0;



                AddRow(group.Key.ToString("yyyy-MM"), FormatCurrency(totalSales), FormatCurrency(monthCost), FormatCurrency(profit), $"{margin:N2}%");

                grandProfit += profit;
            }

            AddSummaryLine($"Total Months: {monthly.Count}");
            AddSummaryLine($"Total Profit: {FormatCurrency(grandProfit)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
