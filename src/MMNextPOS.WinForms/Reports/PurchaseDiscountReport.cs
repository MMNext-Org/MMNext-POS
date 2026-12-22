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
    /// Purchase Discount Report - discounts applied on purchases.
    /// </summary>
    public class PurchaseDiscountReport : TableReportBase
    {
        public PurchaseDiscountReport(IPurchaseService purchaseService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Purchase Discount Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Purchase #", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Discount", 0.9f, ReportTextAlign.Right),
                new TableColumn("Net Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.DiscountAmount > 0 && p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandDiscount = 0m;

            foreach (var purchase in purchases)
            {
                var supplier = purchase.SupplierId > 0
                    ? await _supplierService!.GetByIdAsync(purchase.SupplierId, cancellationToken)
                    : null;



                AddRow(purchase.PurchaseDate.ToString("yyyy-MM-dd"), purchase.InvoiceNo, supplier?.Name ?? "Walk-in", FormatCurrency(purchase.DiscountAmount), FormatCurrency(purchase.NetAmount));

                grandDiscount += purchase.DiscountAmount;
            }

            AddSummaryLine($"Total Discount: {FormatCurrency(grandDiscount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
