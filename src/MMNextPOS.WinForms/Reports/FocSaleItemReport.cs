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
    /// FOC Sale Item Report (rptFocSaleItem, T3) - free-of-charge sale items (zero-price lines).
    /// </summary>
    public class FocSaleItemReport : TableReportBase
    {
        public FocSaleItemReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "FOC Sale Item Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Free", 0.9f, ReportTextAlign.Center),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var focLines = new List<(DateTime Date, string Name, string Sku, int Qty, decimal Discount)>();

            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var d in details.Where(d => d.UnitPrice == 0 || d.DiscountAmount >= d.UnitPrice * d.Quantity))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    focLines.Add((sale.SaleDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}", d.Quantity, d.DiscountAmount));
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
