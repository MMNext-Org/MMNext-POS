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
    /// Purchase Price History Report - historical purchase prices by product.
    /// </summary>
    public class StockPurPriceHistoryReport : TableReportBase
    {
        public StockPurPriceHistoryReport(IProductService productService, IPurchaseService purchaseService)
            : base(new TableTemplate(
            "Purchase Price History Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalEntries = 0;

            foreach (var purchase in purchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);



                    AddRow(purchase.PurchaseDate.ToString("yyyy-MM-dd"), product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", FormatCurrency(detail.UnitPrice), detail.Quantity.ToString());

                    totalEntries++;
                }
            }

            AddSummaryLine($"Total Price Entries: {totalEntries}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
