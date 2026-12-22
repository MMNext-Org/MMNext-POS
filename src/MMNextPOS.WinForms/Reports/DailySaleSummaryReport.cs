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
    /// Daily Sale Summary Report - simple list of sales for a date with totals.
    /// </summary>
    public class DailySaleSummaryReport : TableReportBase
    {
        public DailySaleSummaryReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new TableTemplate(
            "Daily Sale Summary",
            new[]
            {
                new TableColumn("Sale #", 1f, ReportTextAlign.Center),
                new TableColumn("Time", 1f, ReportTextAlign.Center),
                new TableColumn("Customer", 2.2f, ReportTextAlign.Left),
                new TableColumn("Items", 2.2f, ReportTextAlign.Center),
                new TableColumn("Payment", 1f, ReportTextAlign.Center),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        /// <summary>
        /// Populates the report with sales data for a specific date.
        /// </summary>
        public async Task PopulateAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            // Get all sales for the date (inclusive range)
            var fromDate = reportDate.Date;
            var toDate = fromDate.AddDays(1);

            var allSales = await _salesService!.GetAllAsync(fromDate, toDate, null, null, null, cancellationToken);
            var sales = allSales.Where(s => s.SaleDate >= fromDate && s.SaleDate < toDate).ToList();

            AddParameterLine($"Date: {fromDate:yyyy-MM-dd}");

            // Clear existing detail rows (keep header row)

            decimal grandTotal = 0m;
            int totalItems = 0;
            decimal cashTotal = 0m;
            decimal creditTotal = 0m;

            foreach (var sale in sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId > 0
                    ? await _customerService!.GetByIdAsync(sale.CustomerId, cancellationToken)
                    : null;

                var saleDetails = await _salesService.GetSaleDetailsAsync(sale.Id, cancellationToken);
                int itemCount = saleDetails.Sum(d => d.Quantity);
                totalItems += itemCount;

                // Determine payment type (simplified - use status or payment method)
                string paymentType = "Cash"; // Default assumption
                decimal saleAmount = sale.TotalAmount;

                if (sale.Status == "Voided" || sale.Status == "Returned")
                {
                    paymentType = "Void/Return";
                }

                // For this spike, assume cash if customerId=0, credit otherwise
                if (sale.CustomerId == 0)
                    cashTotal += saleAmount;
                else
                    creditTotal += saleAmount;

                grandTotal += saleAmount;



                AddRow(sale.Id.ToString(), sale.SaleDate.ToString("HH:mm"), customer?.Name ?? "Walk-in", itemCount.ToString(), paymentType, FormatCurrency(saleAmount));
            }

            AddSummaryLine($"Total Sales: {sales.Count}");
            AddSummaryLine($"Total Amount: {FormatCurrency(grandTotal)}");
            AddSummaryLine($"Total Items: {totalItems}");
            AddSummaryLine($"Cash: {FormatCurrency(cashTotal)}");
            AddSummaryLine($"Credit: {FormatCurrency(creditTotal)}");
        }

        /// <summary>
        /// Generates the daily sale summary as PDF bytes.
        /// </summary>
        public async Task<byte[]> GenerateSummaryAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(reportDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
