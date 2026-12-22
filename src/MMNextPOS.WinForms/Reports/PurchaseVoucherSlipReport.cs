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
    /// Purchase Voucher Slip Report - slip-format purchase document.
    /// </summary>
    public class PurchaseVoucherSlipReport : VoucherReportBase
    {
        public PurchaseVoucherSlipReport(IPurchaseService purchaseService, IProductService productService, ISupplierService supplierService)
            : base(new VoucherTemplate(
            "Purchase Voucher Slip",
            new[]
            {
                new TableColumn("Purchase #", 1.0f, ReportTextAlign.Center),
                new TableColumn("Date", 1.0f, ReportTextAlign.Center),
                new TableColumn("Supplier", 2.2f, ReportTextAlign.Left),
                new TableColumn("Product", 2.2f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Unit Price", 1.2f, ReportTextAlign.Right),
                new TableColumn("Line Total", 2.2f, ReportTextAlign.Right)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
        }

        public async Task PopulateAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var purchase = await _purchaseService!.GetByIdAsync(purchaseId, cancellationToken);
            if (purchase == null) return;

            var supplier = purchase.SupplierId > 0
                ? await _supplierService!.GetByIdAsync(purchase.SupplierId, cancellationToken)
                : null;

            AddMetaLine($"Voucher Date: {purchase.PurchaseDate:yyyy-MM-dd}");


            decimal grandTotal = 0m;
            int totalItems = 0;

            var purchaseDetails = await _purchaseService.GetPurchaseDetailsAsync(purchaseId, cancellationToken);

            foreach (var detail in purchaseDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                AddRow(purchaseId.ToString(), purchase.PurchaseDate.ToString("yyyy-MM-dd HH:mm"), supplier?.Name ?? "Walk-in", product?.Name ?? $"Product {detail.ProductId}", detail.Quantity.ToString(), FormatCurrency(detail.UnitPrice), FormatCurrency(detail.LineTotal));

                grandTotal += detail.LineTotal;
                totalItems += detail.Quantity;
            }

            AddTotalsLine($"Total Items: {totalItems}");
            AddTotalsLine($"Total Amount: {FormatCurrency(grandTotal)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(purchaseId, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
