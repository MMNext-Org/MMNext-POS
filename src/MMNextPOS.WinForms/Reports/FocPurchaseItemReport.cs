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
    /// FOC Purchase Item Report (rptFocPurchaseItem, T3) - free-of-charge purchase lines.
    /// </summary>
    public class FocPurchaseItemReport : TableReportBase
    {
        public FocPurchaseItemReport(IPurchaseService purchaseService, IProductService productService)
            : base(new TableTemplate(
            "FOC Purchase Item Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Free", 0.9f, ReportTextAlign.Center),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right)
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

            var focLines = new List<(DateTime Date, string Name, string Sku, int Qty, decimal Discount)>();

            foreach (var purchase in purchases.OrderBy(p => p.PurchaseDate))
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var d in details.Where(d => d.UnitPrice == 0 || d.DiscountAmount >= d.UnitPrice * d.Quantity))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    focLines.Add((purchase.PurchaseDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}", d.Quantity, d.DiscountAmount));
                }
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int grandQty = 0;

            foreach (var item in focLines)
            {

                AddRow(item.Date.ToString("yyyy-MM-dd"), item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Discount));

                grandQty += item.Qty;
            }

            AddSummaryLine($"Total FOC Lines: {focLines.Count}");
            AddSummaryLine($"Total Qty Free: {grandQty}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
