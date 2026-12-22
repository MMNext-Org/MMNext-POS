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
    /// Product By Supplier Report - products grouped by supplier.
    /// </summary>
    public class ProductBySupplierReport : TableReportBase
    {
        public ProductBySupplierReport(IPurchaseService purchaseService, ISupplierService supplierService, IProductService productService)
            : base(new TableTemplate(
            "Product By Supplier Report",
            new[]
            {
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Total Purchased", 1.2f, ReportTextAlign.Center)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);

            // Aggregate products by supplier from purchase details
            var supplierProducts = new Dictionary<int, List<(string Name, string Sku, int Qty)>>();

            foreach (var purchase in allPurchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!supplierProducts.TryGetValue(purchase.SupplierId, out var products))
                    {
                        products = new List<(string, string, int)>();
                        supplierProducts[purchase.SupplierId] = products;
                    }

                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                    products.Add((product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", detail.Quantity));
                }
            }


            int totalSuppliers = 0;
            int totalProducts = 0;

            foreach (var kvp in supplierProducts.OrderBy(k => k.Key))
            {
                totalSuppliers++;
                var supplier = await _supplierService!.GetByIdAsync(kvp.Key, cancellationToken);

                foreach (var item in kvp.Value)
                {
                    totalProducts++;



                    AddRow(supplier?.Name ?? $"Supplier #{kvp.Key}", item.Name, item.Sku, item.Qty.ToString());
                }
            }

            AddSummaryLine($"Total Suppliers: {totalSuppliers}");
            AddSummaryLine($"Total Products: {totalProducts}");
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
