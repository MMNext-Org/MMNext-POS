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
    /// Low Stock Report - products below reorder point that need restocking.
    /// </summary>
    public class LowStockReport : TableReportBase
    {
        public LowStockReport(IProductService productService, IInventoryService inventoryService, ICustomerService customerService)
            : base(new TableTemplate(
            "Low Stock Report",
            new[]
            {
                new TableColumn("SKU", 0.9f, ReportTextAlign.Left),
                new TableColumn("Product Name", 2.2f, ReportTextAlign.Left),
                new TableColumn("Current Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Reorder Point", 1f, ReportTextAlign.Center),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var lowStockProducts = allProducts.Where(p => !p.IsDeleted && p.IsActive && p.StockQuantity <= p.MinStockAlertLevel).ToList();

            AddParameterLine($"Report Date: {DateTime.UtcNow:yyyy-MM-dd}");


            decimal grandEstValue = 0m;

            foreach (var product in lowStockProducts.OrderBy(p => p.Sku))
            {
                var reorderQty = (product.MinStockAlertLevel ?? 0) - product.StockQuantity;
                var estValue = reorderQty * product.Price;
                grandEstValue += estValue;



                AddRow(product.Sku, product.Name, product.StockQuantity.ToString(), product.MinStockAlertLevel.ToString(), $"Reorder {reorderQty}");
            }

            AddSummaryLine($"Total Low Stock Items: {lowStockProducts.Count}");
            AddSummaryLine($"Estimated Restock Value: {FormatCurrency(grandEstValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
