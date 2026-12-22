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
    /// Net Sales Amount Report - net sales breakdown by date range.
    /// </summary>
    public class NetSalesAmountReport : TableReportBase
    {
        public NetSalesAmountReport(ISalesService salesService)
            : base(new TableTemplate(
            "Net Sales Amount Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Invoice #", 1f, ReportTextAlign.Center),
                new TableColumn("Subtotal", 1.2f, ReportTextAlign.Right),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Tax", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.OrderBy(s => s.SaleDate).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandSubtotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var sale in sales)
            {


                AddRow(sale.SaleDate.ToString("yyyy-MM-dd"), sale.InvoiceNo ?? $"Sale #{sale.Id}", FormatCurrency(sale.SubTotal), FormatCurrency(sale.DiscountAmount), FormatCurrency(sale.TaxAmount), FormatCurrency(sale.NetAmount));

                grandSubtotal += sale.SubTotal;
                grandDiscount += sale.DiscountAmount;
                grandTax += sale.TaxAmount;
                grandNet += sale.NetAmount;
            }

            AddSummaryLine($"Total Subtotal: {FormatCurrency(grandSubtotal)}");
            AddSummaryLine($"Total Discount: {FormatCurrency(grandDiscount)}");
            AddSummaryLine($"Total Tax: {FormatCurrency(grandTax)}");
            AddSummaryLine($"Total Net: {FormatCurrency(grandNet)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
