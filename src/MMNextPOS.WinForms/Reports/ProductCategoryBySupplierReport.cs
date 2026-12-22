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
    /// Product Category By Supplier Report - product categories grouped by supplier.
    /// </summary>
    public class ProductCategoryBySupplierReport : TableReportBase
    {
        public ProductCategoryBySupplierReport(IPurchaseService purchaseService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Product Category By Supplier Report",
            new[]
            {
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Category", 1f, ReportTextAlign.Left),
                new TableColumn("Product Count", 2.2f, ReportTextAlign.Center),
                new TableColumn("Total Purchased", 1.2f, ReportTextAlign.Center)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);

            // Aggregate purchases by supplier/product category using product SKU prefix as category proxy
            var supplierCategories = new Dictionary<int, Dictionary<string, int>>();

            foreach (var purchase in allPurchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!supplierCategories.TryGetValue(purchase.SupplierId, out var categories))
                    {
                        categories = new Dictionary<string, int>();
                        supplierCategories[purchase.SupplierId] = categories;
                    }

                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                    var category = string.IsNullOrEmpty(product?.Sku) ? "General" : product.Sku.Substring(0, Math.Min(3, product.Sku.Length));

                    if (!categories.ContainsKey(category))
                        categories[category] = 0;
                    categories[category] += detail.Quantity;
                }
            }


            int totalSuppliers = 0;
            int totalCategories = 0;

            foreach (var kvp in supplierCategories.OrderBy(k => k.Key))
            {
                totalSuppliers++;
                var supplier = await _supplierService!.GetByIdAsync(kvp.Key, cancellationToken);

                foreach (var catKvp in kvp.Value.OrderByDescending(c => c.Value))
                {
                    totalCategories++;



                    AddRow(supplier?.Name ?? $"Supplier #{kvp.Key}", catKvp.Key, catKvp.Value.ToString(), catKvp.Value.ToString());
                }
            }

            AddSummaryLine($"Total Suppliers: {totalSuppliers}");
            AddSummaryLine($"Total Categories: {totalCategories}");
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
