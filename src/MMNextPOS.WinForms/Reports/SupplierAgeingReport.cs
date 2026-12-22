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
    /// Supplier Ageing Report - supplier payables bucketed into age ranges.
    /// </summary>
    public class SupplierAgeingReport : TableReportBase
    {
        public SupplierAgeingReport(IOutstandingService outstandingService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Supplier Ageing Report",
            new[]
            {
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Current", 1f, ReportTextAlign.Right),
                new TableColumn("1-30 Days", 1f, ReportTextAlign.Right),
                new TableColumn("31-60 Days", 1f, ReportTextAlign.Right),
                new TableColumn("61-90 Days", 1f, ReportTextAlign.Right),
                new TableColumn("90+ Days", 1f, ReportTextAlign.Right),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var outstandings = await _outstandingService!.GetAllSupplierOutstandingAsync(cancellationToken);
            var suppliers = outstandings
                .GroupBy(o => o.SupplierId)
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            decimal grandCurrent = 0m;
            decimal grand30 = 0m;
            decimal grand60 = 0m;
            decimal grand90 = 0m;
            decimal grandTotal = 0m;

            foreach (var group in suppliers)
            {
                var supplier = await _supplierService!.GetByIdAsync(group.Key, cancellationToken);
                var items = group.Where(o => o.TransactionDate <= asOfDate && o.Balance > 0).ToList();

                if (items.Count == 0) continue;

                decimal current = 0m, d30 = 0m, d60 = 0m, d90 = 0m;

                foreach (var item in items)
                {
                    var days = (asOfDate - item.TransactionDate).Days;
                    var balance = item.Balance;

                    if (days <= 0) current += balance;
                    else if (days <= 30) d30 += balance;
                    else if (days <= 60) d60 += balance;
                    else if (days <= 90) d90 += balance;
                    else // No 90+ bucket in this version; treat as 60+
                        d60 += balance;
                }

                var total = current + d30 + d60 + d90;



                AddRow(supplier?.Name ?? $"Supplier #{group.Key}", FormatCurrency(current), FormatCurrency(d30), FormatCurrency(d60), FormatCurrency(d90), "0.00", FormatCurrency(total));

                grandCurrent += current;
                grand30 += d30;
                grand60 += d60;
                grand90 += d90;
                grandTotal += total;
            }

            AddSummaryLine($"Current: {FormatCurrency(grandCurrent)}");
            AddSummaryLine($"1-30 Days: {FormatCurrency(grand30)}");
            AddSummaryLine($"31-60 Days: {FormatCurrency(grand60)}");
            AddSummaryLine($"61-90 Days: {FormatCurrency(grand90)}");
            AddSummaryLine($"Total: {FormatCurrency(grandTotal)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
