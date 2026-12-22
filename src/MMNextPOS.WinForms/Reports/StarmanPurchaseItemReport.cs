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
    /// Starman Purchase Item Report (rptStarPurchaseItemReport, T3) - item purchase summary across sites.
    /// </summary>
    public class StarmanPurchaseItemReport : TableReportBase
    {
        public StarmanPurchaseItemReport(IPurchaseService purchaseService, IProductService productService)
            : base(new TableTemplate(
            "Starman Purchase Item Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Purchased", 0.9f, ReportTextAlign.Center),
                new TableColumn("Purchase Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .ToList();

            var itemPurchases = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var purchase in purchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!itemPurchases.TryGetValue(detail.ProductId, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    itemPurchases[detail.ProductId] = (
                        existing.Name,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = itemPurchases
                .Select(kv => new { kv.Key, kv.Value.Name, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {


                AddRow(item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Amount));

                grandAmount += item.Amount;
            }

            AddSummaryLine($"Total Products: {ranked.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
