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
    /// Purchase Invoice Report - detailed A4 invoice for a purchase transaction.
    /// </summary>
    public class PurchaseInvoiceReport : VoucherReportBase
    {
        private Purchase? _currentPurchase;
        private List<PurchaseDetail> _purchaseDetails = new();

        public PurchaseInvoiceReport(IPurchaseService purchaseService, IProductService productService, ISupplierService supplierService, ISettingService settingService)
            : base(new VoucherTemplate(
            "Purchase Invoice",
            // Columns match the populated detail rows; the XtraReport
            // header declared 7 columns for 4-cell rows.
            new[]
            {
                new TableColumn("Product", 2.4f, ReportTextAlign.Left),
                new TableColumn("Qty", 0.7f, ReportTextAlign.Center),
                new TableColumn("Unit Cost", 1.1f, ReportTextAlign.Right),
                new TableColumn("Total", 1.2f, ReportTextAlign.Right)
            },
            VoucherPaper.A4,
            ShowSignatures: true))
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _settingService = settingService ?? throw new ArgumentNullException(nameof(settingService));
        }

        public async Task PopulateAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _currentPurchase = await _purchaseService!.GetByIdAsync(purchaseId, cancellationToken);
            if (_currentPurchase == null)
                throw new InvalidOperationException($"Purchase #{purchaseId} not found");

            // Populate header
            AddMetaLine($"PO #: PO-{_currentPurchase.Id:D6}");
            AddMetaLine($"Order Date: {FormatDate(_currentPurchase.PurchaseDate)}");
            AddMetaLine($"Expected Date: {FormatDate(_currentPurchase.PurchaseDate.AddDays(30))}");

            // Supplier info
            var supplier = await _supplierService!.GetByIdAsync(_currentPurchase.SupplierId, cancellationToken);
            if (supplier != null)
            {
                AddMetaLine(supplier.Name);
                AddMetaLine(supplier.Address ?? "");
                AddMetaLine($"Phone: {supplier.Phone ?? "N/A"}");
                AddMetaLine($"Email: {supplier.Email ?? "N/A"}");
            }

            // Populate detail rows from purchase details
            if (_purchaseDetails != null)
            {

                foreach (var detail in _purchaseDetails)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);
                    AddRow(
                        product?.Name ?? detail.ProductId.ToString(),
                        detail.Quantity.ToString(),
                        FormatCurrency(detail.UnitPrice),
                        FormatCurrency(detail.Quantity * detail.UnitPrice));
                }
            }
        }

        public async Task<byte[]> GeneratePurchaseInvoiceAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(purchaseId, cancellationToken);

            return CreateDocument().ToPdfBytes();
        }
    }
}
