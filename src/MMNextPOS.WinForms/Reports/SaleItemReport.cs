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
    /// Sale Item Report - item sales summary with product breakdown.
    /// </summary>
    public class SaleItemReport : TableReportBase
    {
        public SaleItemReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Sale Item Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Center),
                new TableColumn("Sales Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            var itemSales = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!itemSales.TryGetValue(detail.ProductId, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    itemSales[detail.ProductId] = (
                        existing.Name,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = itemSales
                .Select(kv => new { kv.Key, kv.Value.Name, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalItems = 0;
            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {


                AddRow(item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Amount));

                totalItems += item.Qty;
                grandAmount += item.Amount;
            }

            AddSummaryLine($"Total Items: {totalItems}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
