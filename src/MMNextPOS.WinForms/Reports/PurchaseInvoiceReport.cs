using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraPrinting;
using DevExpress.Drawing.Printing;
using DevExpress.XtraReports.UI;
using System.Windows.Forms;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Purchase Order Report - detailed A4 order for a purchase transaction.
    /// </summary>
    public class PurchaseInvoiceReport : BaseReport
    {
        // Non-nullable, constructor-injected service references (shadow the
        // nullable protected fields on BaseReport on purpose).
        private new readonly IPurchaseService _purchaseService;
        private new readonly IProductService _productService;
        private new readonly ISupplierService _supplierService;
        private new readonly ISettingService _settingService;

        // Header controls
        private XRLabel _poNumberLabel = null!;
        private XRLabel _invoiceDateLabel = null!;
        private XRLabel _dueDateLabel = null!;
        private XRLabel _supplierNameLabel = null!;
        private XRLabel _supplierAddressLabel = null!;
        private XRLabel _supplierPhoneLabel = null!;
        private XRLabel _supplierEmailLabel = null!;
        private XRTable _detailTable = null!;

        // Footer controls
        private XRLabel _subtotalLabel = null!;
        private XRLabel _discountLabel = null!;
        private XRLabel _taxLabel = null!;
        private XRLabel _totalLabel = null!;
        private XRLabel _amountPaidLabel = null!;
        private XRLabel _balanceDueLabel = null!;
        private XRLabel _notesLabel = null!;
        private XRLabel _purchaseBalanceNoteLabel = null!;

        private Purchase? _currentPurchase;

        public PurchaseInvoiceReport(
            IPurchaseService purchaseService,
            IProductService productService,
            ISupplierService supplierService,
            ISettingService settingService)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));
            _settingService = settingService ?? throw new ArgumentNullException(nameof(settingService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptPurchaseOrder";
            DisplayName = "Purchase Order";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9.75f);

            var headerBand = new ReportHeaderBand { HeightF = 320 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 300 };
            var pageFooterBand = new PageFooterBand { HeightF = 50 };

            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(footerBand);
            Bands.Add(pageFooterBand);

            BuildHeader(headerBand);
            BuildDetail(detailBand);
            BuildFooter(footerBand);
            BuildPageFooter(pageFooterBand);
        }

        private void BuildHeader(ReportHeaderBand band)
        {
            float yPos = 10;
            float leftMargin = 0;
            float rightHalf = 363.5f;
            float leftHalf = 363.5f;

            // Company Header
            var companyPanel = CreateCompanyHeader(0, leftHalf);
            companyPanel.LocationF = new PointF(leftMargin, yPos);
            band.Controls.Add(companyPanel);
            yPos += 90;

            // Purchase-order title
            var titleLabel = new XRLabel
            {
                Name = "PurchaseOrderTitleLabel",
                Text = "PURCHASE ORDER",
                Font = new Font("Segoe UI", 20, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                LocationF = new PointF(rightHalf, 20),
                SizeF = new SizeF(rightHalf - 20, 40),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(titleLabel);

            // Purchase-order number & dates
            var infoTable = new XRTable
            {
                LocationF = new PointF(rightHalf, 70),
                SizeF = new SizeF(rightHalf - 20, 80),
                Font = new Font("Segoe UI", 9)
            };

            _poNumberLabel = new XRLabel { Name = "PurchaseOrderNumberLabel", Text = "PO #: ", Font = new Font("Segoe UI", 9) };
            _invoiceDateLabel = new XRLabel { Name = "PurchaseDateLabel", Text = "Order Date: ", Font = new Font("Segoe UI", 9) };
            _dueDateLabel = new XRLabel { Name = "ExpectedDateLabel", Text = "Expected Date: Not specified", Font = new Font("Segoe UI", 9) };

            infoTable.Rows.Add(CreateInfoRow("PO #:", _poNumberLabel));
            infoTable.Rows.Add(CreateInfoRow("Order Date:", _invoiceDateLabel));
            infoTable.Rows.Add(CreateInfoRow("Expected:", _dueDateLabel));

            band.Controls.Add(infoTable);
            yPos += 100;

            // Supplier Info
            var supplierPanel = new XRPanel
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(leftHalf, 100),
                Borders = BorderSide.All,
                BorderColor = Color.LightGray,
                BorderWidth = 1
            };

            var supplierLabel = new XRLabel
            {
                Text = "SUPPLIER:",
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                LocationF = new PointF(5, 5),
                SizeF = new SizeF(leftHalf - 10, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            supplierPanel.Controls.Add(supplierLabel);

            _supplierNameLabel = new XRLabel
            {
                Name = "SupplierNameLabel",
                Text = "Supplier Name",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(5, 25),
                SizeF = new SizeF(leftHalf - 10, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            supplierPanel.Controls.Add(_supplierNameLabel);

            _supplierAddressLabel = new XRLabel
            {
                Name = "SupplierAddressLabel",
                Text = "Address",
                Font = new Font("Segoe UI", 8),
                LocationF = new PointF(5, 47),
                SizeF = new SizeF(leftHalf - 10, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            supplierPanel.Controls.Add(_supplierAddressLabel);

            _supplierPhoneLabel = new XRLabel
            {
                Text = "Phone: ",
                Font = new Font("Segoe UI", 8),
                LocationF = new PointF(5, 69),
                SizeF = new SizeF(leftHalf - 10, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            supplierPanel.Controls.Add(_supplierPhoneLabel);

            _supplierEmailLabel = new XRLabel
            {
                Text = "Email: ",
                Font = new Font("Segoe UI", 8),
                LocationF = new PointF(5, 91),
                SizeF = new SizeF(leftHalf - 10, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            supplierPanel.Controls.Add(_supplierEmailLabel);

            band.Controls.Add(supplierPanel);

            // Order Info
            var orderPanel = new XRPanel
            {
                LocationF = new PointF(rightHalf, yPos),
                SizeF = new SizeF(rightHalf - 20, 100),
                Borders = BorderSide.All,
                BorderColor = Color.LightGray,
                BorderWidth = 1
            };

            var orderLabel = new XRLabel
            {
                Text = "ORDER INFO:",
                Font = new Font("Segoe UI", 8, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 122, 204),
                LocationF = new PointF(5, 5),
                SizeF = new SizeF(rightHalf - 30, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            orderPanel.Controls.Add(orderLabel);

            var buyerLabel = new XRLabel
            {
                Text = "Buyer: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(5, 30),
                SizeF = new SizeF(rightHalf - 30, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            orderPanel.Controls.Add(buyerLabel);

            var paymentTermsLabel = new XRLabel
            {
                Text = "Payment Terms: Not specified",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(5, 55),
                SizeF = new SizeF(rightHalf - 30, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            orderPanel.Controls.Add(paymentTermsLabel);

            var referenceLabel = new XRLabel
            {
                Text = "Reference: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(5, 80),
                SizeF = new SizeF(rightHalf - 30, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            orderPanel.Controls.Add(referenceLabel);

            band.Controls.Add(orderPanel);

            yPos += 110;

            // Detail table header
            _detailTable = new XRTable
            {
                Name = "PurchaseOrderDetailTable",
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 30),
                Font = new Font("Segoe UI", 9)
            };
            _detailTable.Rows.Add(CreateHeaderRow(new[] { "#", "Product", "Qty", "Unit Cost", "Disc.", "Tax", "Total" }));
        }

        private new XRTableRow CreateInfoRow(string label, XRLabel valueLabel)
        {
            var row = new XRTableRow { HeightF = 25 };

            var labelCell = new XRTableCell
            {
                Text = label,
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Borders = BorderSide.None,
                TextAlignment = TextAlignment.MiddleRight,
                Padding = new PaddingInfo(5, 10, 3, 3),
                WidthF = 100
            };

            var valueCell = new XRTableCell
            {
                Controls = { valueLabel },
                Borders = BorderSide.None,
                TextAlignment = TextAlignment.MiddleLeft,
                Padding = new PaddingInfo(5, 5, 3, 3)
            };

            row.Cells.Add(labelCell);
            row.Cells.Add(valueCell);
            return row;
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable.LocationF = new PointF(0, 0);
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 10;
            float width = 727;
            float rightAlign = 363.5f;

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(width, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            // Totals table (right-aligned)
            var totalsTable = new XRTable
            {
                LocationF = new PointF(rightAlign, yPos),
                SizeF = new SizeF(300, 100),
                Font = new Font("Segoe UI", 9)
            };

            _subtotalLabel = new XRLabel { Name = "SubtotalValueLabel", Text = "Subtotal: ", Font = new Font("Segoe UI", 9) };
            _discountLabel = new XRLabel { Name = "DiscountValueLabel", Text = "Discount: ", Font = new Font("Segoe UI", 9) };
            _taxLabel = new XRLabel { Name = "TaxValueLabel", Text = "Tax: ", Font = new Font("Segoe UI", 9) };
            _totalLabel = new XRLabel { Name = "TotalValueLabel", Text = "Total: ", Font = new Font("Segoe UI", 10, FontStyle.Bold) };

            totalsTable.Rows.Add(CreateInfoRow("Subtotal:", _subtotalLabel));
            totalsTable.Rows.Add(CreateInfoRow("Discount:", _discountLabel));
            totalsTable.Rows.Add(CreateInfoRow("Tax:", _taxLabel));
            totalsTable.Rows.Add(CreateTotalRow("Total:", _totalLabel));

            band.Controls.Add(totalsTable);
            yPos += 110;

            // Current purchase-record payment summary
            var paymentTable = new XRTable
            {
                Name = "PurchasePaymentTable",
                LocationF = new PointF(rightAlign, yPos),
                SizeF = new SizeF(300, 60),
                Font = new Font("Segoe UI", 9)
            };

            _amountPaidLabel = new XRLabel { Name = "AmountPaidValueLabel", Text = "Paid on current purchase record: ", Font = new Font("Segoe UI", 9) };
            _balanceDueLabel = new XRLabel { Name = "BalanceDueValueLabel", Text = "Current purchase-record balance: ", Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.FromArgb(200, 80, 80) };

            paymentTable.Rows.Add(CreateInfoRow("Paid on current purchase record:", _amountPaidLabel));
            paymentTable.Rows.Add(CreateTotalRow("Current purchase-record balance:", _balanceDueLabel));

            band.Controls.Add(paymentTable);
            yPos += 70;

            // Notes
            var notesLabel = new XRLabel
            {
                Text = "Notes:",
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(notesLabel);
            yPos += 22;

            _notesLabel = new XRLabel
            {
                Text = "Please deliver by the expected date.",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 40),
                TextAlignment = TextAlignment.MiddleLeft,
                Multiline = true
            };
            band.Controls.Add(_notesLabel);
            yPos += 45;

            // Payment disclosure
            _purchaseBalanceNoteLabel = new XRLabel
            {
                Name = "PurchaseOrderPaymentDisclosureLabel",
                Text = "Note: Paid and balance values reflect the current purchase record and exclude later supplier payments.",
                Font = new Font("Segoe UI", 7),
                ForeColor = Color.Gray,
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 30),
                TextAlignment = TextAlignment.MiddleLeft,
                Multiline = true
            };
            band.Controls.Add(_purchaseBalanceNoteLabel);
        }

        private void BuildPageFooter(PageFooterBand band)
        {
            var pageInfo = new XRPageInfo
            {
                Format = "Page {0} of {1}",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.Gray,
                LocationF = new PointF(0, 10),
                SizeF = new SizeF(350, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(pageInfo);

            var printDate = new XRLabel
            {
                Text = $"Printed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.Gray,
                LocationF = new PointF(377, 10),
                SizeF = new SizeF(350, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(printDate);
        }

        private new XRTableRow CreateTotalRow(string label, XRLabel valueLabel)
        {
            var row = new XRTableRow { HeightF = 30 };

            var labelCell = new XRTableCell
            {
                Text = label,
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                BackColor = Color.FromArgb(240, 240, 240),
                Borders = BorderSide.None,
                TextAlignment = TextAlignment.MiddleRight,
                Padding = new PaddingInfo(5, 10, 5, 5),
                WidthF = 100
            };

            var valueCell = new XRTableCell
            {
                Controls = { valueLabel },
                BackColor = Color.FromArgb(240, 240, 240),
                Borders = BorderSide.None,
                TextAlignment = TextAlignment.MiddleRight,
                Padding = new PaddingInfo(5, 5, 5, 5)
            };

            row.Cells.Add(labelCell);
            row.Cells.Add(valueCell);
            return row;
        }

        /// <summary>
        /// Populates the report with purchase data.
        /// </summary>
        public async Task PopulateAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            _currentPurchase = await _purchaseService.GetByIdAsync(purchaseId, cancellationToken);
            if (_currentPurchase == null)
                throw new InvalidOperationException($"Purchase #{purchaseId} not found");

            var purchaseDetails = await _purchaseService.GetPurchaseDetailsAsync(purchaseId, cancellationToken);

            // Populate header
            _poNumberLabel.Text = $"PO #: {_currentPurchase.InvoiceNo}";
            _invoiceDateLabel.Text = $"Order Date: {FormatDate(_currentPurchase.PurchaseDate)}";
            _dueDateLabel.Text = "Expected Date: Not specified";

            // Supplier info
            var supplier = await _supplierService.GetByIdAsync(_currentPurchase.SupplierId, cancellationToken);
            _supplierNameLabel.Text = supplier?.Name ?? $"Supplier #{_currentPurchase.SupplierId}";
            _supplierAddressLabel.Text = supplier?.Address ?? "";
            _supplierPhoneLabel.Text = $"Phone: {supplier?.Phone ?? "N/A"}";
            _supplierEmailLabel.Text = $"Email: {supplier?.Email ?? "N/A"}";

            // Populate detail rows from purchase details
            if (_detailTable != null)
            {
                // Clear existing rows (except header)
                XRTableRow? headerRow = _detailTable.Rows.Count > 0 ? _detailTable.Rows[0] : null;
                _detailTable.Rows.Clear();
                if (headerRow != null)
                {
                    _detailTable.Rows.Add(headerRow);
                }

                for (var index = 0; index < purchaseDetails.Count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var detail = purchaseDetails[index];
                    var product = await _productService.GetByIdAsync(detail.ProductId, cancellationToken);
                    var row = CreateDetailRow(new[]
                    {
                        (index + 1).ToString(),
                        product?.Name ?? detail.ProductId.ToString(),
                        detail.Quantity.ToString(),
                        FormatCurrency(detail.UnitPrice),
                        FormatCurrency(detail.DiscountAmount),
                        FormatCurrency(detail.TaxAmount),
                        FormatCurrency(detail.LineTotal)
                    });
                    _detailTable.Rows.Add(row);
                }
            }

            _subtotalLabel.Text = FormatCurrency(_currentPurchase.TotalAmount);
            _discountLabel.Text = FormatCurrency(_currentPurchase.DiscountAmount);
            _taxLabel.Text = FormatCurrency(_currentPurchase.TaxAmount);
            _totalLabel.Text = FormatCurrency(_currentPurchase.NetAmount);
            _amountPaidLabel.Text = FormatCurrency(_currentPurchase.PaidAmount);
            _balanceDueLabel.Text = FormatCurrency(_currentPurchase.NetAmount - _currentPurchase.PaidAmount);
            _notesLabel.Text = string.IsNullOrWhiteSpace(_currentPurchase.Notes) ? "—" : _currentPurchase.Notes;
        }

        public async Task<byte[]> GeneratePurchaseOrderAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(purchaseId, cancellationToken);

            using var stream = new System.IO.MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
