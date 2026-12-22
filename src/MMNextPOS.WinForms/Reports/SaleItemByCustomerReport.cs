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
    /// Sale Item By Customer Report - item sales grouped by customer.
    /// </summary>
    public class SaleItemByCustomerReport : TableReportBase
    {
        public SaleItemByCustomerReport(ISalesService salesService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sale Item By Customer Report",
            new[]
            {
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty Sold", 0.9f, ReportTextAlign.Center),
                new TableColumn("Sales Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            var customerItemSales = new Dictionary<(int CustomerId, int ProductId), (string CustomerName, string ProductName, string Sku, int Qty, decimal Amount)>();

            foreach (var sale in allSales)
            {
                var customer = await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken);
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var detail in details)
                {
                    var key = (sale.CustomerId, detail.ProductId);
                    if (!customerItemSales.TryGetValue(key, out var existing))
                    {
                        var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                        existing = (customer?.Name ?? $"Customer #{sale.CustomerId}", product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", 0, 0);
                    }
                    customerItemSales[key] = (
                        existing.CustomerName,
                        existing.ProductName,
                        existing.Sku,
                        existing.Qty + detail.Quantity,
                        existing.Amount + detail.LineTotal
                    );
                }
            }

            var ranked = customerItemSales
                .Select(kv => new { kv.Key.CustomerId, kv.Key.ProductId, kv.Value.CustomerName, kv.Value.ProductName, kv.Value.Sku, kv.Value.Qty, kv.Value.Amount })
                .OrderByDescending(x => x.Amount)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalCustomers = 0;
            decimal grandAmount = 0m;

            foreach (var item in ranked)
            {


                AddRow(item.CustomerName, item.ProductName, item.Sku, item.Qty.ToString(), FormatCurrency(item.Amount));

                grandAmount += item.Amount;
            }

            totalCustomers = ranked.Select(x => x.CustomerId).Distinct().Count();

            AddSummaryLine($"Total Customers: {totalCustomers}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
