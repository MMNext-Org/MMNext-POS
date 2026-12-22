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
    /// Purchase by Item Report - aggregates purchases by product.
    /// </summary>
    public class PurchaseItemReport : TableReportBase
    {
        public PurchaseItemReport(IPurchaseService purchaseService, IProductService productService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Purchases by Item Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Left),
                new TableColumn("Qty Purchased", 0.9f, ReportTextAlign.Right),
                new TableColumn("Total Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases.Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1)).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            // Aggregate by product
            var itemAggregates = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var purchase in purchases)
            {
                var purchaseDetails = await _purchaseService.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);

                foreach (var detail in purchaseDetails)
                {
                    if (itemAggregates.ContainsKey(detail.ProductId))
                    {
                        var existing = itemAggregates[detail.ProductId];
                        itemAggregates[detail.ProductId] = (existing.Name, existing.Sku, existing.Qty + detail.Quantity, existing.Amount + detail.LineTotal);
                    }
                    else
                    {
                        itemAggregates[detail.ProductId] = ($"Product {detail.ProductId}", $"P{detail.ProductId}", detail.Quantity, detail.LineTotal);
                    }
                }
            }

            var sortedItems = itemAggregates.OrderByDescending(kv => kv.Value.Amount).ToList();


            AddSummaryLine($"Total Items Purchased: {sortedItems.Sum(i => i.Value.Qty)}");
            AddSummaryLine($"Total Amount: {FormatCurrency(sortedItems.Sum(i => i.Value.Amount))}");
            AddSummaryLine($"Distinct Products: {sortedItems.Count}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
