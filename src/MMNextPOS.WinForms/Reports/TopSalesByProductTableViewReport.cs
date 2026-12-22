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
    /// Top Sales by Product Table View Report - top-selling products in table format.
    /// </summary>
    public class TopSalesByProductTableViewReport : TableReportBase
    {
        public TopSalesByProductTableViewReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new TableTemplate(
            "Top Sales by Product Table View",
            new[]
            {
                new TableColumn("Rank", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Left),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Right),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("% of Total", 1.2f, ReportTextAlign.Right)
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
            var sales = allSales.ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            // Aggregate by product
            var itemAggregates = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in sales)
            {
                var saleDetails = await _salesService.GetSaleDetailsAsync(sale.Id, cancellationToken);

                foreach (var detail in saleDetails)
                {
                    if (itemAggregates.ContainsKey(detail.ProductId))
                    {
                        var existing = itemAggregates[detail.ProductId];
                        itemAggregates[detail.ProductId] = (existing.Name, existing.Sku, existing.Qty + detail.Quantity, existing.Amount + detail.LineTotal);
                    }
                    else
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        itemAggregates[detail.ProductId] = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", detail.Quantity, detail.LineTotal);
                    }
                }
            }

            var totalAmount = itemAggregates.Sum(kv => kv.Value.Amount);
            var sortedItems = itemAggregates.OrderByDescending(kv => kv.Value.Qty).Take(20).ToList();


            AddSummaryLine($"Total Transactions: {sales.Count}");
            AddSummaryLine($"Total Quantity: {sortedItems.Sum(i => i.Value.Qty)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
