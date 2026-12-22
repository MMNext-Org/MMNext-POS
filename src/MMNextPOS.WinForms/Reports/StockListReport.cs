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
    /// Stock List Report - lists all products with current stock levels.
    /// </summary>
    public class StockListReport : TableReportBase
    {
        private List<Product> _products = new();

        public StockListReport(IProductService productService, IInventoryService inventoryService, ISettingService settingService)
            : base(new TableTemplate(
            "Stock List Report",
            new[]
            {
                new TableColumn("Sku", 0.9f, ReportTextAlign.Left),
                new TableColumn("Name", 2.2f, ReportTextAlign.Left),
                new TableColumn("Category", 1f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Right),
                new TableColumn("Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Value", 1.2f, ReportTextAlign.Right),
                new TableColumn("Min Stock", 1f, ReportTextAlign.Left),
                new TableColumn("Low Stock", 1f, ReportTextAlign.Left)
            }, Landscape: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _settingService = settingService ?? throw new ArgumentNullException(nameof(settingService));
        }

        /// <summary>
        /// Populates the report with stock data.
        /// </summary>
        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var products = await _productService!.GetAllAsync(cancellationToken);
            _products = (products?.ToList() ?? new List<Product>())!;

            // Note: Product model has no CategoryId; filtering by category deferred
            // until model supports CategoryId navigation property.

            // Update header (use fixed "All Locations" since Product has no LocationId)
            AddParameterLine($"As of: {DateTime.Today:yyyy-MM-dd}");
            AddParameterLine("Location: All Locations");
            AddParameterLine("Filter: All Products");

            // Update summary
            int totalProducts = _products.Count;
            decimal totalValue = _products.Sum(p => p.Price * p.StockQuantity);
            int lowStockCount = _products.Count(p => p.StockQuantity <= 10);

            AddSummaryLine($"Total Products: {totalProducts}");
            AddSummaryLine($"Total Stock Value: {FormatCurrency(totalValue)}");
            AddSummaryLine($"Low Stock Items: {lowStockCount}");
        }

        public async Task<byte[]> GenerateStockListAsync(
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
