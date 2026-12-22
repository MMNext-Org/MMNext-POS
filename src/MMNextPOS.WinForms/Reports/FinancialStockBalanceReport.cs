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
    /// Financial Stock Balance Report - stock balance with financial value.
    /// </summary>
    public class FinancialStockBalanceReport : TableReportBase
    {
        public FinancialStockBalanceReport(IProductService productService)
            : base(new TableTemplate(
            "Financial Stock Balance Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Quantity", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Cost", 1.2f, ReportTextAlign.Right),
                new TableColumn("Value", 1.2f, ReportTextAlign.Right)
            }))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts
                .Where(p => p.IsActive && !p.IsDeleted && p.StockQuantity > 0)
                .OrderBy(p => p.Name)
                .ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            int totalProducts = 0;
            int totalQuantity = 0;
            decimal grandValue = 0m;

            foreach (var product in products)
            {
                totalProducts++;
                totalQuantity += product.StockQuantity;
                var value = product.StockQuantity * product.Price;
                grandValue += value;



                AddRow(product.Name, product.Sku, product.StockQuantity.ToString(), FormatCurrency(product.Price), FormatCurrency(value));
            }

            AddSummaryLine($"Total Products: {totalProducts}");
            AddSummaryLine($"Total Quantity: {totalQuantity}");
            AddSummaryLine($"Total Value: {FormatCurrency(grandValue)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
