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
    /// Receivable Payment History Report - customer payment history against receivables.
    /// </summary>
    public class ReceivablePaymentHistoryReport : TableReportBase
    {
        private readonly IPaymentService _paymentService;

        public ReceivablePaymentHistoryReport(IPaymentService paymentService, ICustomerService customerService)
            : base(new TableTemplate(
            "Receivable Payment History Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Payment #", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Sale #", 1f, ReportTextAlign.Center),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allPayments = await _paymentService!.GetAllAsync(cancellationToken);
            var payments = allPayments
                .Where(p => p.PaymentType == "Customer" && p.PaymentDate >= dateFrom && p.PaymentDate < dateTo.AddDays(1))
                .OrderBy(p => p.PaymentDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalPayments = 0;
            decimal grandAmount = 0m;

            foreach (var payment in payments)
            {
                var customer = payment.CustomerId > 0
                    ? await _customerService!.GetByIdAsync(payment.CustomerId.Value, cancellationToken)
                    : null;



                AddRow(payment.PaymentDate.ToString("yyyy-MM-dd"), payment.PaymentNo, customer?.Name ?? "Walk-in", payment.SaleId > 0 ? $"INV-{payment.SaleId:D6}" : "N/A", FormatCurrency(payment.Amount), payment.Status);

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
