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
    /// Purchase Detail Report - line-level detail of purchases for a date range with item breakdowns.
    /// </summary>
    public class PurchaseDetailReport : TableReportBase
    {
        public PurchaseDetailReport(IPurchaseService purchaseService, ICustomerService customerService)
            : base(new TableTemplate(
            "Purchase Detail Report",
            new[]
            {
                new TableColumn("Purchase #", 1f, ReportTextAlign.Center),
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.9f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Line Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases.Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate <= dateTo).ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandTotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var purchase in purchases.OrderBy(p => p.PurchaseDate))
            {
                var supplier = purchase.SupplierId > 0
                    ? await _supplierService!.GetByIdAsync(purchase.SupplierId, cancellationToken)
                    : null;

                var purchaseDetails = await _purchaseService.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);

                foreach (var detail in purchaseDetails)
                {


                    AddRow(purchase.Id.ToString(), purchase.PurchaseDate.ToString("yyyy-MM-dd HH:mm"), supplier?.Name ?? "Walk-in", $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.LineTotal));

                    grandTotal += detail.LineTotal;
                    grandDiscount += detail.DiscountAmount;
                    grandTax += detail.TaxAmount;
                    grandNet += purchase.NetAmount;
                }
            }

            AddSummaryLine($"Total Purchases: {purchases.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandTotal)}");
            AddSummaryLine($"Total Discount: {FormatCurrency(grandDiscount)}");
            AddSummaryLine($"Total Tax: {FormatCurrency(grandTax)}");
            AddSummaryLine($"Total Net: {FormatCurrency(grandNet)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
