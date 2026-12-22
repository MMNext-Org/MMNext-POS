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
    /// Warehouse Stock Balance Report (rptWarehouseStockBalance, T3) - stock balance for warehouse sites.
    /// </summary>
    public class WarehouseStockBalanceReport : TableReportBase
    {
        public WarehouseStockBalanceReport(IProductService productService, ILocationService locationService)
            : base(new TableTemplate(
            "Warehouse Stock Balance Report",
            new[]
            {
                new TableColumn("Warehouse", 1f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Quantity", 0.9f, ReportTextAlign.Center),
                new TableColumn("Value", 1.2f, ReportTextAlign.Right)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var warehouses = locations.Where(l => !l.IsHeadquarter).OrderBy(l => l.Name).ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts.Where(p => p.IsActive && !p.IsDeleted && p.StockQuantity > 0).OrderBy(p => p.Name).ToList();

            int totalProducts = 0;
            decimal grandValue = 0m;

            foreach (var warehouse in warehouses.DefaultIfEmpty())
            {
                var warehouseName = warehouse?.Name ?? "All Warehouses";

                foreach (var product in products)
                {
                    var value = product.StockQuantity * product.Price;


                    AddRow(warehouseName, product.Name, product.Sku, product.StockQuantity.ToString(), FormatCurrency(value));

                    totalProducts++;
                    grandValue += value;
                }
            }

            AddSummaryLine($"Total Products: {totalProducts}");
            AddSummaryLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
