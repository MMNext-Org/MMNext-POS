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
    /// Live Sale Voucher A5 Report - A5 format live sale voucher.
    /// </summary>
    public class LiveSaleVoucherA5Report : VoucherReportBase
    {
        public LiveSaleVoucherA5Report(ISalesService salesService, IProductService productService, ICustomerService customerService)
            : base(new VoucherTemplate(
            "Live Sale Voucher - A5",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 1.0f, ReportTextAlign.Center),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Line Total", 2.2f, ReportTextAlign.Right)
            },
            VoucherPaper.A5,
            ShowSignatures: true))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
        }

        public async Task PopulateAsync(int saleTempId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var saleDetails = await _salesService!.GetSaleDetailsAsync(saleTempId, cancellationToken) ?? new List<SaleDetail>();


            decimal subtotal = 0m;
            decimal discount = 0m;
            decimal tax = 0m;

            foreach (var detail in saleDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                AddRow(product?.Name ?? $"Product {detail.ProductId}", product?.Sku ?? $"P{detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.LineTotal));

                subtotal += detail.LineTotal;
                discount += detail.DiscountAmount;
                tax += detail.TaxAmount;
            }

            var total = subtotal - discount + tax;

            AddMetaLine($"Sale Date: {DateTime.Now:yyyy-MM-dd HH:mm}");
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
