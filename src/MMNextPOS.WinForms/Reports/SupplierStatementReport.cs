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
    /// Supplier Statement Report - supplier statement of account.
    /// </summary>
    public class SupplierStatementReport : TableReportBase
    {
        private readonly IPaymentService _paymentService;

        public SupplierStatementReport(IPurchaseService purchaseService, IPaymentService paymentService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Supplier Statement Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Type", 1f, ReportTextAlign.Center),
                new TableColumn("Reference", 1f, ReportTextAlign.Left),
                new TableColumn("Debit", 1f, ReportTextAlign.Right),
                new TableColumn("Credit", 1f, ReportTextAlign.Right),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
                .ToList();

            var allPayments = await _paymentService!.GetAllAsync(cancellationToken);
            var payments = allPayments
                .Where(p => p.PaymentType == "Supplier" && p.PaymentDate >= dateFrom && p.PaymentDate < dateTo.AddDays(1))
                .OrderBy(p => p.PaymentDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandPurchases = 0m;
            decimal grandPayments = 0m;
            decimal runningBalance = 0m;

            // Add purchase rows
            foreach (var purchase in purchases)
            {
                runningBalance += purchase.TotalAmount;
                grandPurchases += purchase.TotalAmount;



                AddRow(purchase.PurchaseDate.ToString("yyyy-MM-dd"), "Purchase", purchase.InvoiceNo, FormatCurrency(purchase.TotalAmount), "0.00", FormatCurrency(runningBalance));
            }

            // Add payment rows
            foreach (var payment in payments)
            {
                runningBalance -= payment.Amount;
                grandPayments += payment.Amount;



                AddRow(payment.PaymentDate.ToString("yyyy-MM-dd"), "Payment", payment.PaymentNo, "0.00", FormatCurrency(payment.Amount), FormatCurrency(runningBalance));
            }

            AddSummaryLine($"Total Purchases: {FormatCurrency(grandPurchases)}");
            AddSummaryLine($"Total Payments: {FormatCurrency(grandPayments)}");
            AddSummaryLine($"Balance: {FormatCurrency(runningBalance)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
