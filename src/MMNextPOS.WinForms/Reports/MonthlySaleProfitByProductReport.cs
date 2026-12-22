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
    /// Monthly Sale Profit By Product Report - monthly product sales (cost data not tracked).
    /// </summary>
    public class MonthlySaleProfitByProductReport : TableReportBase
    {
        public MonthlySaleProfitByProductReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Monthly Sale Profit By Product Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Center),
                new TableColumn("Sales Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            var productSales = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    if (!productSales.TryGetValue(detail.ProductId, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    productSales[detail.ProductId] = (
                        existing.Name,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = productSales
                .Select(kv => new { kv.Key, kv.Value.Name, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {


                AddRow(item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Amount));

                grandAmount += item.Amount;
            }

            AddSummaryLine($"Total Products: {ranked.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
