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
    /// Outstanding Report - shows customer and supplier outstanding balances.
    /// </summary>
    public class OutstandingReport : TableReportBase
    {
        private List<CustomerOutstanding> _customerOutstandings = new();
        private List<SupplierOutstanding> _supplierOutstandings = new();

        public OutstandingReport(IOutstandingService outstandingService, ICustomerService customerService, ISupplierService supplierService)
            : base(new TableTemplate(
            "Outstanding Balances Report",
            new[]
            {
                new TableColumn("Customer #{co.CustomerId}", 2.2f, ReportTextAlign.Right),
                new TableColumn("INV-{co.SaleId:D6}", 1f, ReportTextAlign.Right),
                new TableColumn("N/A", 1f, ReportTextAlign.Left)
            }))
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        /// <summary>
        /// Populates the report with outstanding data.
        /// </summary>
        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            // Use GetAllCustomerOutstandingAsync / GetAllSupplierOutstandingAsync
            // since the per-customer variants require a customerId that this report doesn't have.
            _customerOutstandings = (await _outstandingService!.GetAllCustomerOutstandingAsync(cancellationToken) ?? new List<CustomerOutstanding>()).ToList()!;
            _supplierOutstandings = (await _outstandingService!.GetAllSupplierOutstandingAsync(cancellationToken) ?? new List<SupplierOutstanding>()).ToList()!;

            // Filter by asOfDate: keep only records with TransactionDate <= asOfDate
            _customerOutstandings = _customerOutstandings
                .Where(co => co.TransactionDate <= asOfDate)
                .ToList();
            _supplierOutstandings = _supplierOutstandings
                .Where(so => so.TransactionDate <= asOfDate)
                .ToList();

            // Update header
            AddParameterLine($"As of: {FormatDate(asOfDate)}");

            // Populate customer table
            decimal customerTotal = 0;
            AddRow(TableRowStyle.Section, "Customer Outstanding");
            foreach (var co in _customerOutstandings)
            {
                var customer = await _customerService!.GetByIdAsync(co.CustomerId, cancellationToken);
                AddRow(customer?.Name ?? $"Customer #{co.CustomerId}", co.SaleId > 0 ? $"INV-{co.SaleId:D6}" : "N/A", FormatDate(co.TransactionDate), FormatDate(co.TransactionDate.AddDays(30)), FormatCurrency(co.DebitAmount), FormatCurrency(co.CreditAmount), FormatCurrency(co.Balance));
                customerTotal += co.Balance;
            }

            // Add customer total row
            AddRow(TableRowStyle.Subtotal, "Customer Total:", FormatCurrency(customerTotal));

            // Populate supplier table
            decimal supplierTotal = 0;
            AddRow(TableRowStyle.Section, "Supplier Outstanding");
            foreach (var so in _supplierOutstandings)
            {
                var supplier = await _supplierService!.GetByIdAsync(so.SupplierId, cancellationToken);
                AddRow(supplier?.Name ?? $"Supplier #{so.SupplierId}", so.PurchaseId > 0 ? $"PO-{so.PurchaseId:D6}" : "N/A", FormatDate(so.TransactionDate), FormatDate(so.TransactionDate.AddDays(30)), FormatCurrency(so.DebitAmount), FormatCurrency(so.CreditAmount), FormatCurrency(so.Balance));
                supplierTotal += so.Balance;
            }

            // Add supplier total row
            AddRow(TableRowStyle.Subtotal, "Supplier Total:", FormatCurrency(supplierTotal));

            // Update footer
            AddSummaryLine($"Total Receivables: {FormatCurrency(customerTotal)}");
            AddSummaryLine($"Total Payables: {FormatCurrency(supplierTotal)}");

            var netPosition = customerTotal - supplierTotal;
            AddSummaryLine($"Net Position: {FormatCurrency(netPosition)}");
        }

        public async Task<byte[]> GenerateOutstandingAsync(
            DateTime asOfDate,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
