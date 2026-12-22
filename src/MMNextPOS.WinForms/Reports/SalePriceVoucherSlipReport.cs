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
    /// Sale Price Voucher Slip Report (rptSalePriceVoucherSlip, T3) - sale price change voucher.
    /// </summary>
    public class SalePriceVoucherSlipReport : VoucherReportBase
    {
        public SalePriceVoucherSlipReport(IProductService productService)
            : base(new VoucherTemplate(
            "Sale Price Voucher Slip",
            new[]
            {
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("SKU", 1.0f, ReportTextAlign.Center),
                new TableColumn("Sale Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Stock", 2.2f, ReportTextAlign.Center)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts.Where(p => p.IsActive && !p.IsDeleted).OrderBy(p => p.Name).ToList();

            AddMetaLine($"As of Date: {asOfDate:yyyy-MM-dd}");


            foreach (var product in products)
            {
                AddRow(product.Name, product.Sku, FormatCurrency(product.Price), product.StockQuantity.ToString());
            }

            AddTotalsLine($"Total Products: {products.Count}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
