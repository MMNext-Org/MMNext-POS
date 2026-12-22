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
    /// Live Sale Slip Report - real-time slip for the active/live sale draft.
    /// </summary>
    public class LiveSaleSlipReport : VoucherReportBase
    {
        public LiveSaleSlipReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new VoucherTemplate(
            "Live Sale Slip",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Total", 2.2f, ReportTextAlign.Right)
            },
            VoucherPaper.Thermal80))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(int saleTempId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            // For live sale, we work with SaleTemp (draft) data
            var saleDetails = await _salesService!.GetSaleDetailsAsync(saleTempId, cancellationToken) ?? new List<SaleDetail>();


            decimal subtotal = 0m;
            decimal discount = 0m;
            decimal tax = 0m;

            foreach (var detail in saleDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                AddRow(product?.Name ?? $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.LineTotal));

                subtotal += detail.LineTotal;
                discount += detail.DiscountAmount;
                tax += detail.TaxAmount;
            }

            var total = subtotal - discount + tax;

            AddMetaLine($"Date: {DateTime.Now:yyyy-MM-dd HH:mm}");
            AddMetaLine("Customer: Walk-in");
            AddTotalsLine($"Subtotal: {FormatCurrency(subtotal)}");
            AddTotalsLine($"Discount: {FormatCurrency(discount)}");
            AddTotalsLine($"Tax: {FormatCurrency(tax)}");
            AddTotalsLine($"Total: {FormatCurrency(total)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(int saleTempId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(saleTempId, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
