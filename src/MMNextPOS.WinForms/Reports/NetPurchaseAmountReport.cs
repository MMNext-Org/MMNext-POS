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
    /// Net Purchase Amount Report - net purchase breakdown by date range.
    /// </summary>
    public class NetPurchaseAmountReport : TableReportBase
    {
        public NetPurchaseAmountReport(IPurchaseService purchaseService)
            : base(new TableTemplate(
            "Net Purchase Amount Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Invoice #", 1f, ReportTextAlign.Center),
                new TableColumn("Subtotal", 1.2f, ReportTextAlign.Right),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Tax", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandSubtotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var purchase in purchases)
            {


                AddRow(purchase.PurchaseDate.ToString("yyyy-MM-dd"), purchase.InvoiceNo, FormatCurrency(purchase.TotalAmount), FormatCurrency(purchase.DiscountAmount), FormatCurrency(purchase.TaxAmount), FormatCurrency(purchase.NetAmount));

                grandSubtotal += purchase.TotalAmount;
                grandDiscount += purchase.DiscountAmount;
                grandTax += purchase.TaxAmount;
                grandNet += purchase.NetAmount;
            }

            AddSummaryLine($"Total Subtotal: {FormatCurrency(grandSubtotal)}");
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
