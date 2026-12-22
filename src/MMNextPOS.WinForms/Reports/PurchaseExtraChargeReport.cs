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
    /// Purchase Extra Charge Report (rptPurchaseExtraChargeReport, T3) - purchase lines with extra charges.
    /// </summary>
    public class PurchaseExtraChargeReport : TableReportBase
    {
        public PurchaseExtraChargeReport(IPurchaseService purchaseService, IProductService productService)
            : base(new TableTemplate(
            "Purchase Extra Charge Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 0.9f, ReportTextAlign.Center),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Extra Charge", 1f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .ToList();

            var charged = new List<(DateTime Date, string Name, string Sku, int Qty, decimal Charge)>();

            foreach (var purchase in purchases.OrderBy(p => p.PurchaseDate))
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);
                foreach (var d in details.Where(d => d.TaxAmount > 0))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    charged.Add((purchase.PurchaseDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}", d.Quantity, d.TaxAmount));
                }
            }

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandCharge = 0m;

            foreach (var item in charged)
            {

                AddRow(item.Date.ToString("yyyy-MM-dd"), item.Name, item.Sku, item.Qty.ToString(), FormatCurrency(item.Charge));

                grandCharge += item.Charge;
            }

            AddSummaryLine($"Total Charge Lines: {charged.Count}");
            AddSummaryLine($"Total Extra Charge: {FormatCurrency(grandCharge)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
