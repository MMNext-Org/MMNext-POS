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
    /// Sales Detail Report - line-level detail of sales for a date range with item breakdowns.
    /// </summary>
    public class SalesDetailReport : TableReportBase
    {
        public SalesDetailReport(ISalesService salesService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sales Detail Report",
            new[]
            {
                new TableColumn("Sale #", 1f, ReportTextAlign.Center),
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Line Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo, null, null, null, cancellationToken);
            var sales = allSales.Where(s => s.SaleDate >= dateFrom && s.SaleDate < dateTo.AddDays(1)).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandTotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var sale in sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId > 0
                    ? await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken)
                    : null;

                var saleDetails = await _salesService.GetSaleDetailsAsync(sale.Id, cancellationToken);

                foreach (var detail in saleDetails)
                {


                    AddRow(sale.Id.ToString(), sale.SaleDate.ToString("yyyy-MM-dd HH:mm"), customer?.Name ?? "Walk-in", $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.LineTotal));

                    grandTotal += detail.LineTotal;
                    grandDiscount += detail.DiscountAmount;
                    grandTax += detail.TaxAmount;
                    grandNet += sale.TotalAmount;
                }
            }

            AddSummaryLine($"Total Sales: {sales.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandTotal)}");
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
