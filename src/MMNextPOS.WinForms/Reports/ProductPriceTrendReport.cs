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
    /// Product Price Trend Report (rptProductPriceTrend, T3) - product price levels across the catalogue.
    /// </summary>
    public class ProductPriceTrendReport : TableReportBase
    {
        public ProductPriceTrendReport(IProductService productService)
            : base(new TableTemplate(
            "Product Price Trend Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Current Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Stock", 1f, ReportTextAlign.Center),
                new TableColumn("Price Band", 1.2f, ReportTextAlign.Center)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts.Where(p => p.IsActive && !p.IsDeleted).OrderBy(p => p.Name).ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            string Band(decimal price) => price switch
            {
                < 1000m => "Low",
                < 10000m => "Medium",
                < 100000m => "High",
                _ => "Premium"
            };

            foreach (var product in products)
            {

                AddRow(product.Name, product.Sku, FormatCurrency(product.Price), product.StockQuantity.ToString(), Band(product.Price));
            }

            AddSummaryLine($"Total Products: {products.Count}");
            AddSummaryLine($"Average Price: {FormatCurrency(products.Count > 0 ? products.Average(p => p.Price) : 0)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
