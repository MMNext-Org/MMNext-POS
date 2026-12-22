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
    /// Service Charge Report (rptServiceChargeReport, T3) - sale lines with service/tax charges.
    /// </summary>
    public class ServiceChargeReport : TableReportBase
    {
        public ServiceChargeReport(ISalesService salesService, IProductService productService)
            : base(new TableTemplate(
            "Service Charge Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Charge", 1f, ReportTextAlign.Right),
                new TableColumn("Line Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var charged = new List<(DateTime Date, string Name, string Sku, int Qty, decimal UnitPrice, decimal Charge, decimal LineTotal)>();

            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var d in details.Where(d => d.TaxAmount > 0))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    charged.Add((sale.SaleDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}",
                        d.Quantity, d.UnitPrice, d.TaxAmount, d.LineTotal));
                }
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandCharge = 0m;

            foreach (var item in charged)
            {


                AddRow(item.Date.ToString("yyyy-MM-dd"), item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.UnitPrice), FormatCurrency(item.Charge), FormatCurrency(item.LineTotal));

                grandCharge += item.Charge;
            }

            AddSummaryLine($"Total Charge Lines: {charged.Count}");
            AddSummaryLine($"Total Service Charge: {FormatCurrency(grandCharge)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
