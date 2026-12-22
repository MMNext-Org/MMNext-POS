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
    /// Sale Receipt Report – 80 mm thermal receipt localized for Myanmar
    /// and English. Column headers and labels come from
    /// <see cref="ITranslationService"/>; Myanmar text renders through the
    /// Pyidaungsu GDI+ path in the template engine. The detail rows keep
    /// the original 7 cells (qty, item, qty, price, discount, tax, total)
    /// even though the XtraReport header declared only 4 columns.
    /// </summary>
    public class SaleReceiptReport : VoucherReportBase
    {
        private readonly ITranslationService _translationService;
        private Sale? _currentSale;
        private List<SaleDetail> _saleDetails = new();

        public SaleReceiptReport(ISalesService salesService, IProductService productService, ICustomerService customerService, ITranslationService translationService)
            : base(new VoucherTemplate(
            "Sale Receipt (Bilingual)",
            new[]
            {
                new TableColumn("#", 0.5f, ReportTextAlign.Center),
                new TableColumn(translationService.GetText("Item"), 2.2f, ReportTextAlign.Left),
                new TableColumn(translationService.GetText("Qty"), 0.6f, ReportTextAlign.Center),
                new TableColumn(translationService.GetText("Price"), 1.0f, ReportTextAlign.Right),
                new TableColumn(translationService.GetText("Discount"), 0.9f, ReportTextAlign.Right),
                new TableColumn(translationService.GetText("Tax"), 0.8f, ReportTextAlign.Right),
                new TableColumn(translationService.GetText("Total"), 1.1f, ReportTextAlign.Right)
            },
            VoucherPaper.Thermal80))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));
            _translationService = translationService ?? throw new ArgumentNullException(nameof(translationService));
        }

        public async Task PopulateAsync(int saleId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _currentSale = await _salesService!.GetByIdAsync(saleId, cancellationToken);
            if (_currentSale == null)
                throw new InvalidOperationException($"Sale #{saleId} not found");

            AddMetaLine($"{_translationService.GetText("ReceiptNo")}: {_currentSale.Id}");
            AddMetaLine($"{_translationService.GetText("Date")}: {FormatDateTime(_currentSale.SaleDate)}");

            var customer = _currentSale.CustomerId > 0
                ? await _customerService!.GetByIdAsync(_currentSale.CustomerId, cancellationToken)
                : null;

            var custName = customer?.Name ?? "Walk-in";
            AddMetaLine($"{_translationService.GetText("Customer")}: {custName}");
            AddMetaLine($"{_translationService.GetText("Advance")}: User #{_currentSale.Id}");

            _saleDetails = (await _salesService.GetSaleDetailsAsync(_currentSale.Id, cancellationToken)).ToList();
            foreach (var detail in _saleDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                var prodName = product?.Name ?? $"Product {detail.ProductId}";

                AddRow(
                    detail.Quantity.ToString(),
                    prodName,
                    detail.Quantity.ToString(),
                    FormatCurrency(detail.UnitPrice),
                    FormatCurrency(detail.DiscountAmount),
                    FormatCurrency(detail.TaxAmount),
                    FormatCurrency(detail.Quantity * detail.UnitPrice - detail.DiscountAmount + detail.TaxAmount));
            }

            var subtotal = _saleDetails.Sum(d => d.Quantity * d.UnitPrice);
            var discount = _saleDetails.Sum(d => d.DiscountAmount);
            var tax = _saleDetails.Sum(d => d.TaxAmount);
            var total = subtotal - discount + tax;

            AddTotalsLine($"{_translationService.GetText("Total")}: {FormatCurrency(subtotal)}");
            AddTotalsLine($"{_translationService.GetText("Discount")}: {FormatCurrency(discount)}");
            AddTotalsLine($"{_translationService.GetText("Tax")}: {FormatCurrency(tax)}");
            AddTotalsLine($"{_translationService.GetText("Total")}: {FormatCurrency(total)}");
            AddTotalsLine(_translationService.GetText("ThankYou"));
            AddTotalsLine(_translationService.GetText("VisitAgain"));
        }

        public async Task<byte[]> GenerateReceiptAsync(int saleId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(saleId, cancellationToken);
            return CreateDocument().ToPdfBytes();
        }
    }
}
