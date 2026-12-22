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
    /// Sale History Report - detailed list of sales transactions with filtering.
    /// </summary>
    public class SaleHistoryReport : TableReportBase
    {
        private List<Sale> _sales = new();

        public SaleHistoryReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new TableTemplate(
            "Sale History Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Left),
                new TableColumn("Invoice #", 1f, ReportTextAlign.Left),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Items", 2.2f, ReportTextAlign.Left),
                new TableColumn("Payment", 1f, ReportTextAlign.Left),
                new TableColumn("Status", 1f, ReportTextAlign.Left),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        /// <summary>
        /// Populates the report with sale history data.
        /// </summary>
        public async Task PopulateAsync(
            DateTime fromDate,
            DateTime toDate,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _sales = (await _salesService!.GetAllAsync(fromDate, toDate, customerId, status, locationId, cancellationToken) ?? new List<Sale>()).ToList()!;

            // Re-apply the inclusive date range and customer filters defensively.
            _sales = _sales.Where(s => s.SaleDate >= fromDate && s.SaleDate < toDate.Date.AddDays(1)).ToList();

            if (customerId.HasValue)
                _sales = _sales.Where(s => s.CustomerId == customerId.Value).ToList();

            // Update header
            AddParameterLine($"Period: {FormatDate(fromDate)} to {FormatDate(toDate)}");
            var filters = new List<string>();
            if (customerId.HasValue) filters.Add($"Customer ID: {customerId.Value}");
            AddParameterLine($"Filter: {(filters.Any() ? string.Join(", ", filters) : "All Sales")}");

            // Populate detail rows
            foreach (var sale in _sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId > 0 ? await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken) : null;
                AddRow(FormatDateTime(sale.SaleDate), $"INV-{sale.Id:D6}", customer?.Name ?? "Walk-in", "N/A", "N/A", sale.Status ?? "Open", FormatCurrency(sale.TotalAmount));
            }

            // Update footer
            AddSummaryLine($"Total Transactions: {_sales.Count}");
            var totalAmount = _sales.Sum(s => s.TotalAmount);
            AddSummaryLine($"Total Amount: {FormatCurrency(totalAmount)}");
            AddSummaryLine($"Average Sale: {FormatCurrency(_sales.Any() ? totalAmount / _sales.Count : 0)}");
        }

        public async Task<byte[]> GenerateSaleHistoryAsync(
            DateTime fromDate,
            DateTime toDate,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(fromDate, toDate, customerId, status, locationId, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
