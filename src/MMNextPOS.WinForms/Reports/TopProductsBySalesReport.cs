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
    /// Top Products By Sales Report - products ranked by sales quantity/amount.
    /// </summary>
    public class TopProductsBySalesReport : TableReportBase
    {
        public TopProductsBySalesReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Top Products By Sales Report",
            new[]
            {
                new TableColumn("Rank", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            // Aggregate product sales across all sales in the date range
            var productTotals = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!productTotals.TryGetValue(detail.ProductId, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    productTotals[detail.ProductId] = (
                        existing.Name,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = productTotals
                .Select(kv => new { kv.Key, kv.Value.Name, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .Take(topCount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            int rank = 0;
            foreach (var item in ranked)
            {
                rank++;


                AddRow(rank.ToString(), item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Amount));

                grandAmount += item.Amount;
            }

            AddSummaryLine($"Total Products: {rank}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, int topCount = 10, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, topCount, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
