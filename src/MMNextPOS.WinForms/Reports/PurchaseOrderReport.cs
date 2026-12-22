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
    /// Purchase Order Report (rptPurchaseOrderReport, T2) - purchase orders with supplier details.
    /// </summary>
    public class PurchaseOrderReport : TableReportBase
    {
        public PurchaseOrderReport(IPurchaseService purchaseService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Purchase Order Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Invoice #", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Items", 2.2f, ReportTextAlign.Center),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var orders = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalOrders = 0;
            decimal grandAmount = 0m;

            foreach (var purchase in orders)
            {
                var supplier = purchase.SupplierId > 0
                    ? await _supplierService!.GetByIdAsync(purchase.SupplierId, cancellationToken)
                    : null;



                AddRow(purchase.PurchaseDate.ToString("yyyy-MM-dd"), purchase.InvoiceNo, supplier?.Name ?? "Walk-in", purchase.PurchaseDetails?.Count.ToString() ?? "0", FormatCurrency(purchase.TotalAmount), purchase.Status);

                totalOrders++;
                grandAmount += purchase.TotalAmount;
            }

            AddSummaryLine($"Total Orders: {totalOrders}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
