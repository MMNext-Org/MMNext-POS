using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Sale Invoice Report - detailed A4 invoice for a sale transaction.
    /// </summary>
    public class SaleInvoiceReport : VoucherReportBase
    {
        private Sale? _currentSale;
        private List<SaleDetail> _saleDetails = new();

        public SaleInvoiceReport(ISalesService salesService, IProductService productService, ICustomerService customerService, ISettingService settingService)
            : base(new VoucherTemplate(
            "Sale Invoice",
            new[]
            {
                new TableColumn("#", 0.5f, ReportTextAlign.Center),
                new TableColumn("Description", 2.4f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.1f, ReportTextAlign.Right),
                new TableColumn("Disc.", 1.1f, ReportTextAlign.Right),
                new TableColumn("Tax", 1.1f, ReportTextAlign.Right),
                new TableColumn("Total", 1.1f, ReportTextAlign.Right)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _settingService = settingService ?? throw new ArgumentNullException(nameof(settingService));
        }

        public async Task PopulateAsync(int saleId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _currentSale = await _salesService!.GetByIdAsync(saleId, cancellationToken);
            if (_currentSale == null)
                throw new InvalidOperationException($"Sale #{saleId} not found");

            // Populate header
            AddMetaLine($"Invoice #: INV-{_currentSale.Id:D6}");
            AddMetaLine($"Date: {FormatDate(_currentSale.SaleDate)}");
            AddMetaLine($"Due Date: {FormatDate(_currentSale.SaleDate.AddDays(30))}");

            // Customer info
            var customer = _currentSale.CustomerId > 0 ? await _customerService!.GetByIdAsync(_currentSale.CustomerId, cancellationToken) : null;
            if (customer != null)
            {
                AddMetaLine(customer.Name);
                AddMetaLine(customer.Address ?? "");
                AddMetaLine($"Phone: {customer.Phone ?? "N/A"}");
                AddMetaLine($"Email: {customer.Email ?? "N/A"}");
            }
            else
            {
                AddMetaLine("Walk-in Customer");
                AddMetaLine("");
                AddMetaLine("Phone: N/A");
                AddMetaLine("Email: N/A");
            }

            // Populate detail rows from sale details
            var saleDetails = await _salesService!.GetSaleDetailsAsync(_currentSale.Id, cancellationToken);
            foreach (var detail in saleDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                AddRow(detail.Quantity.ToString(), product?.Name ?? $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.DiscountAmount), FormatCurrency(detail.TaxAmount), FormatCurrency(detail.Quantity * detail.UnitPrice - detail.DiscountAmount + detail.TaxAmount));
            }

            // Update footer
            var netAmount = _currentSale.TotalAmount;
            AddTotalsLine($"Subtotal: {FormatCurrency(_currentSale.TotalAmount)}");
            AddTotalsLine($"Discount: 0");
            AddTotalsLine($"Tax: 0");
            AddTotalsLine($"Total: {FormatCurrency(_currentSale.TotalAmount)}");
            AddTotalsLine($"Amount Paid: 0");
            AddTotalsLine($"Balance Due: {FormatCurrency(_currentSale.TotalAmount)}");
            AddTotalsLine("Thank you for your business!");
            AddTotalsLine("Terms: Payment due within 30 days. Late payments may incur interest charges.");
        }

        /// <summary>
        /// Generates the complete invoice.
        /// </summary>
        public async Task<byte[]> GenerateInvoiceAsync(int saleId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(saleId, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
