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
    /// Inventory Valuation By Category Report - stock valuation grouped by category.
    /// </summary>
    public class InventoryValuationByCategoryReport : TableReportBase
    {
        public InventoryValuationByCategoryReport(IProductService productService, IInventoryService inventoryService)
            : base(new TableTemplate(
            "Inventory Valuation By Category Report",
            new[]
            {
                new TableColumn("Category", 1f, ReportTextAlign.Left),
                new TableColumn("Product Count", 2.2f, ReportTextAlign.Center),
                new TableColumn("Quantity", 0.9f, ReportTextAlign.Center),
                new TableColumn("Value", 1.2f, ReportTextAlign.Right)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allProducts = await _productService!.GetAllAsync(cancellationToken);

            // Group products by SKU prefix as category proxy (Product model has no CategoryId)
            var categoryProducts = allProducts
                .Where(p => p.IsActive && !p.IsDeleted)
                .GroupBy(p => string.IsNullOrEmpty(p.Sku) ? "General" : p.Sku.Substring(0, Math.Min(3, p.Sku.Length)))
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            int totalCategories = 0;
            decimal grandValue = 0m;

            foreach (var group in categoryProducts)
            {
                totalCategories++;
                var productCount = group.Count();
                var quantity = group.Sum(p => p.StockQuantity);
                var value = group.Sum(p => p.StockQuantity * p.Price);



                AddRow(group.Key, productCount.ToString(), quantity.ToString(), FormatCurrency(value));

                grandValue += value;
            }

            AddSummaryLine($"Total Categories: {totalCategories}");
            AddSummaryLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
