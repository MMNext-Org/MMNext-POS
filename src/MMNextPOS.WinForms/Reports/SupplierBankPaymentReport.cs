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
    /// Supplier Bank Payment Report - supplier payments via bank.
    /// </summary>
    public class SupplierBankPaymentReport : TableReportBase
    {
        private readonly IPaymentService _paymentService;

        public SupplierBankPaymentReport(IPaymentService paymentService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Supplier Bank Payment Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Payment #", 1f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Bank Name", 2.2f, ReportTextAlign.Left),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPayments = await _paymentService!.GetAllAsync(cancellationToken);
            var payments = allPayments
                .Where(p => p.PaymentType == "Supplier" && p.Method == "Bank" && p.PaymentDate >= dateFrom && p.PaymentDate < dateTo.AddDays(1))
                .OrderBy(p => p.PaymentDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalPayments = 0;
            decimal grandAmount = 0m;

            foreach (var payment in payments)
            {
                var supplier = payment.SupplierId > 0
                    ? await _supplierService!.GetByIdAsync(payment.SupplierId.Value, cancellationToken)
                    : null;



                AddRow(payment.PaymentDate.ToString("yyyy-MM-dd"), payment.PaymentNo, supplier?.Name ?? "Walk-in", payment.BankName ?? "-", FormatCurrency(payment.Amount), payment.Status);

                totalPayments++;
                grandAmount += payment.Amount;
            }

            AddSummaryLine($"Total Payments: {totalPayments}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
