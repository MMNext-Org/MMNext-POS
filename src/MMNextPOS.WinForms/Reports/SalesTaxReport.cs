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
    /// Sales Tax Report - tax amounts collected across sales for a date range.
    /// </summary>
    public class SalesTaxReport : TableReportBase
    {
        public SalesTaxReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sales Tax Report",
            new[]
            {
                new TableColumn("Sale #", 1f, ReportTextAlign.Center),
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Net Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Tax Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.Where(s => s.SaleDate >= dateFrom && s.SaleDate < dateTo.AddDays(1) && s.TaxAmount > 0).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandTotal = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var sale in sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId > 0
                    ? await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken)
                    : null;



                AddRow(sale.Id.ToString(), sale.SaleDate.ToString("yyyy-MM-dd HH:mm"), customer?.Name ?? "Walk-in", FormatCurrency(sale.NetAmount), FormatCurrency(sale.TaxAmount), FormatCurrency(sale.NetAmount + sale.TaxAmount));

                grandTotal += sale.NetAmount + sale.TaxAmount;
                grandTax += sale.TaxAmount;
                grandNet += sale.NetAmount;
            }

            AddSummaryLine($"Total Sales: {sales.Count}");
            AddSummaryLine($"Total Tax: {FormatCurrency(grandTax)}");
            AddSummaryLine($"Total Net Amount: {FormatCurrency(grandNet)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
