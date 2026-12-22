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
    /// Customer Statement Report - customer statement of account.
    /// </summary>
    public class CustomerStatementReport : TableReportBase
    {
        private readonly IPaymentService _paymentService;

        public CustomerStatementReport(ISalesService salesService, IPaymentService paymentService, ICustomerService customerService)
            : base(new TableTemplate(
            "Customer Statement Report",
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
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.OrderBy(s => s.SaleDate).ToList();

            var allPayments = await _paymentService!.GetAllAsync(cancellationToken);
            var payments = allPayments
                .Where(p => p.PaymentType == "Customer" && p.PaymentDate >= dateFrom && p.PaymentDate < dateTo.AddDays(1))
                .OrderBy(p => p.PaymentDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandSales = 0m;
            decimal grandPayments = 0m;
            decimal runningBalance = 0m;

            // Add sale rows
            foreach (var sale in sales)
            {
                runningBalance += sale.TotalAmount;
                grandSales += sale.TotalAmount;



                AddRow(sale.SaleDate.ToString("yyyy-MM-dd"), "Sale", sale.InvoiceNo ?? $"Sale #{sale.Id}", FormatCurrency(sale.TotalAmount), "0.00", FormatCurrency(runningBalance));
            }

            // Add payment rows
            foreach (var payment in payments)
            {
                runningBalance -= payment.Amount;
                grandPayments += payment.Amount;



                AddRow(payment.PaymentDate.ToString("yyyy-MM-dd"), "Payment", payment.PaymentNo, "0.00", FormatCurrency(payment.Amount), FormatCurrency(runningBalance));
            }

            AddSummaryLine($"Total Sales: {FormatCurrency(grandSales)}");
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
