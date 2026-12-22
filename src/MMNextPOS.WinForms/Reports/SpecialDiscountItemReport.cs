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
    /// Special Discount Item Report (rptSpecialDiscountItem, T3) - sale lines with special discounts.
    /// </summary>
    public class SpecialDiscountItemReport : TableReportBase
    {
        public SpecialDiscountItemReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Special Discount Item Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Line Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var discounted = new List<(DateTime Date, string Name, string Sku, int Qty, decimal UnitPrice, decimal Discount, decimal LineTotal)>();

            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var d in details.Where(d => d.DiscountAmount > 0))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    discounted.Add((sale.SaleDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}",
                        d.Quantity, d.UnitPrice, d.DiscountAmount, d.LineTotal));
                }
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandDiscount = 0m;

            foreach (var item in discounted)
            {


                AddRow(item.Date.ToString("yyyy-MM-dd"), item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.UnitPrice), FormatCurrency(item.Discount), FormatCurrency(item.LineTotal));

                grandDiscount += item.Discount;
            }

            AddSummaryLine($"Total Discount Lines: {discounted.Count}");
            AddSummaryLine($"Total Discount: {FormatCurrency(grandDiscount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
