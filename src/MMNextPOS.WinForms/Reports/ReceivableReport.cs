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
    /// Receivable Report - accounts receivable / customer outstanding balance.
    /// </summary>
    public class ReceivableReport : TableReportBase
    {
        public ReceivableReport(IOutstandingService outstandingService, ICustomerService customerService)
            : base(new TableTemplate(
            "Receivables Balance",
            new[]
            {
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Sale #", 1f, ReportTextAlign.Center),
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Debit", 1f, ReportTextAlign.Right),
                new TableColumn("Credit", 1f, ReportTextAlign.Right),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right)
            }))
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var outstandings = (await _outstandingService!.GetAllCustomerOutstandingAsync(cancellationToken))
                .Where(o => o.TransactionDate <= asOfDate && o.Balance > 0)
                .OrderBy(o => o.TransactionDate)
                .ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            int totalCustomers = 0;
            decimal grandAmount = 0m;

            foreach (var outstanding in outstandings)
            {
                var customer = await _customerService!.GetByIdAsync(outstanding.CustomerId, cancellationToken);



                AddRow(customer?.Name ?? $"Customer {outstanding.CustomerId}", outstanding.SaleId > 0 ? $"INV-{outstanding.SaleId:D6}" : "N/A", outstanding.TransactionDate.ToString("yyyy-MM-dd"), FormatCurrency(outstanding.DebitAmount), FormatCurrency(outstanding.CreditAmount), FormatCurrency(outstanding.Balance));

                totalCustomers++;
                grandAmount += outstanding.Balance;
            }

            AddSummaryLine($"Total Customers: {totalCustomers}");
            AddSummaryLine($"Total Receivable: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
