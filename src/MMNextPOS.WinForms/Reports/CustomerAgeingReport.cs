using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// AR (Customer) Ageing Report - open receivables bucketed into
    /// 0-30 / 31-60 / 61-90 / 90+ day ranges per customer.
    /// </summary>
    public class CustomerAgeingReport : TableReportBase
    {
        public CustomerAgeingReport(IOutstandingService outstandingService, ICustomerService customerService)
            : base(new TableTemplate(
            "AR Ageing Report (Customer Receivables)",
            new[]
            {
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("0-30 Days", 1f, ReportTextAlign.Left),
                new TableColumn("31-60 Days", 1f, ReportTextAlign.Left),
                new TableColumn("61-90 Days", 1f, ReportTextAlign.Left),
                new TableColumn("90+ Days", 1f, ReportTextAlign.Left),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        /// <summary>
        /// Populates the report with AR ageing data as of the given date.
        /// </summary>
        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var entries = await _outstandingService!.GetCustomerAgeingAsync(asOfDate, cancellationToken);

            AddParameterLine($"As of: {FormatDate(asOfDate)}");

            // Remove rows added by previous PopulateAsync calls (keep header row)

            // Pre-fetch all customers once to avoid N+1 queries inside the row loop.
            var allCustomers = await _customerService!.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var customerNames = allCustomers.ToDictionary(c => c.Id, c => c.Name ?? $"Customer #{c.Id}");

            decimal grandTotal = 0;
            foreach (var entry in entries.OrderBy(e => e.CustomerId))
            {
                AddRow(customerNames.TryGetValue(entry.CustomerId, out var name) ? name : $"Customer #{entry.CustomerId}", FormatCurrency(entry.CurrentBalance), FormatCurrency(entry.Days31To60), FormatCurrency(entry.Days61To90), FormatCurrency(entry.Days90Plus), FormatCurrency(entry.TotalBalance));

                grandTotal += entry.TotalBalance;
            }

            if (entries.Count == 0)
            {
                AddRow("No open receivables", "", "", "", "", "");
            }

            AddSummaryLine(FormatCurrency(grandTotal));
        }

        /// <summary>
        /// Generates the report as PDF bytes.
        /// </summary>
        public async Task<byte[]> GenerateAgeingAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
