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
    /// Inventory Valuation Report - current stock value by product.
    /// </summary>
    public class InventoryValuationReport : TableReportBase
    {
        public InventoryValuationReport(IProductService productService, IInventoryService inventoryService, ICustomerService customerService)
            : base(new TableTemplate(
            "Inventory Valuation Report",
            new[]
            {
                new TableColumn("SKU", 0.9f, ReportTextAlign.Left),
                new TableColumn("Product Name", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty On Hand", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Valuation", 1f, ReportTextAlign.Right)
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
            var activeProducts = allProducts.Where(p => !p.IsDeleted && p.IsActive && p.StockQuantity > 0).ToList();

            AddParameterLine($"Report Date: {DateTime.UtcNow:yyyy-MM-dd}");


            int totalItems = 0;
            decimal grandEstValue = 0m;

            foreach (var product in activeProducts.OrderBy(p => p.Sku))
            {
                var itemValue = product.StockQuantity * product.Price;
                totalItems += product.StockQuantity;
                grandEstValue += itemValue;



                AddRow(product.Sku, product.Name, product.StockQuantity.ToString(), FormatCurrency(product.Price), FormatCurrency(itemValue));
            }

            AddSummaryLine($"Total Items: {totalItems}");
            AddSummaryLine($"Total Inventory Value: {FormatCurrency(grandEstValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
