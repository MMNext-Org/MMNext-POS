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
    /// Payable Report - supplier outstanding balances.
    /// </summary>
    public class PayableReport : TableReportBase
    {
        public PayableReport(IPurchaseService purchaseService, ISupplierService supplierService, IOutstandingService outstandingService)
            : base(new TableTemplate(
            "Supplier Outstanding Report",
            new[]
            {
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Contact", 1f, ReportTextAlign.Left),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right),
                new TableColumn("Status", 1f, ReportTextAlign.Center)
            }))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
        }

        public async Task PopulateAsync(CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSuppliers = await _supplierService!.GetAllAsync(cancellationToken);

            AddParameterLine($"Report Date: {DateTime.UtcNow:yyyy-MM-dd}");


            int totalSuppliers = 0;
            decimal grandTotal = 0m;

            foreach (var supplier in allSuppliers.OrderBy(s => s.Name))
            {
                var outstandings = await _outstandingService!.GetSupplierOutstandingAsync(supplier.Id, cancellationToken);
                var outstandingBalance = outstandings.Sum(o => o.Balance);
                if (outstandingBalance <= 0) continue;

                totalSuppliers++;
                grandTotal += outstandingBalance;



                AddRow(supplier.Name, supplier.Phone ?? "-", FormatCurrency(outstandingBalance), outstandingBalance > 0 ? "Outstanding" : "Paid");
            }

            AddSummaryLine($"Total Suppliers: {totalSuppliers}");
            AddSummaryLine($"Total Outstanding: {FormatCurrency(grandTotal)}");
            AddSummaryLine($"Overdue Balance: {FormatCurrency(grandTotal)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(CancellationToken cancellationToken = default)
        {
            await PopulateAsync(cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
