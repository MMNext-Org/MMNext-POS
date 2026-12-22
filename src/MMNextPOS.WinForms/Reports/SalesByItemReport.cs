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
    /// Sales by Item Report - aggregates sales quantities and amounts by product.
    /// </summary>
    public class SalesByItemReport : TableReportBase
    {
        public SalesByItemReport(ISalesService salesService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sales by Item Report",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Left),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Right),
                new TableColumn("Line Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.Where(s => s.SaleDate >= dateFrom && s.SaleDate < dateTo.AddDays(1)).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            // Aggregate by product
            var itemAggregates = new Dictionary<int, (string Name, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in sales)
            {
                var saleDetails = await _salesService.GetSaleDetailsAsync(sale.Id, cancellationToken);

                foreach (var detail in saleDetails)
                {
                    if (itemAggregates.ContainsKey(detail.ProductId))
                    {
                        var existing = itemAggregates[detail.ProductId];
                        itemAggregates[detail.ProductId] = (existing.Name, existing.Sku, existing.Qty + detail.Quantity, existing.Amount + detail.LineTotal);
                    }
                    else
                    {
                        itemAggregates[detail.ProductId] = ($"Product {detail.ProductId}", $"P{detail.ProductId}", detail.Quantity, detail.LineTotal);
                    }
                }
            }

            var sortedItems = itemAggregates.OrderByDescending(kv => kv.Value.Amount).ToList();


            AddSummaryLine($"Total Items Sold: {sortedItems.Sum(i => i.Value.Qty)}");
            AddSummaryLine($"Total Amount: {FormatCurrency(sortedItems.Sum(i => i.Value.Amount))}");
            AddSummaryLine($"Distinct Products: {sortedItems.Count}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
