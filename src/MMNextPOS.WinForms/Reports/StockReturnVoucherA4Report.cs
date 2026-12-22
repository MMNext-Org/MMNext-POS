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
    /// Stock Return Voucher A4 Report - A4 format stock return document.
    /// </summary>
    public class StockReturnVoucherA4Report : VoucherReportBase
    {
        public StockReturnVoucherA4Report(IProductService productService, IPurchaseReturnService purchaseReturnService)
            : base(new VoucherTemplate(
            "Stock Return Voucher (A4)",
            new[]
            {
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Return #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty Returned", 0.7f, ReportTextAlign.Center),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _purchaseReturnService = purchaseReturnService ?? throw new ArgumentNullException(nameof(purchaseReturnService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allReturns = await _purchaseReturnService!.GetAllAsync(cancellationToken);
            var returns = allReturns
                .Where(r => r.ReturnDate >= dateFrom && r.ReturnDate < dateTo.AddDays(1))
                .OrderBy(r => r.ReturnDate)
                .ToList();

            AddMetaLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            int totalReturns = 0;
            decimal grandAmount = 0m;

            foreach (var ret in returns)
            {
                var details = await _purchaseReturnService!.GetPurchaseReturnDetailsAsync(ret.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                    AddRow(ret.ReturnDate.ToString("yyyy-MM-dd"), ret.ReturnNo, ret.SupplierId > 0 ? $"Supplier {ret.SupplierId}" : "-", product?.Name ?? $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.LineTotal));

                    totalReturns++;
                    grandAmount += detail.LineTotal;
                }
            }

            AddTotalsLine($"Total Returns: {totalReturns}");
            AddTotalsLine($"Total Amount: {FormatCurrency(grandAmount)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
