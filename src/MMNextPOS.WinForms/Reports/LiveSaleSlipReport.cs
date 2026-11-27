using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using DevExpress.Drawing.Printing;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Live Sale Slip Report - real-time slip for the active/live sale draft.
    /// </summary>
    public class LiveSaleSlipReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _saleDateLabel;
        private XRLabel? _customerLabel;
        private XRLabel? _subtotalLabel;
        private XRLabel? _discountLabel;
        private XRLabel? _taxLabel;
        private XRLabel? _totalLabel;

        public LiveSaleSlipReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptLiveSaleSlip";
            DisplayName = "Live Sale Slip";
            PageWidth = 300;
            PageHeight = 1169;
            Margins = new Margins(10, 10, 10, 10);
            PaperKind = DXPaperKind.Custom;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 120 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 80 };

            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(footerBand);

            BuildHeader(headerBand);
            BuildDetail(detailBand);
            BuildFooter(footerBand);
        }

        private void BuildHeader(ReportHeaderBand band)
        {
            float yPos = 5;

            var companyHeader = CreateCompanyHeader(yPos, 280);
            band.Controls.Add(companyHeader);
            yPos += 85;

            var titleLabel = CreateReportTitle("Live Sale Slip", yPos, 280);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _saleDateLabel = new XRLabel
            {
                Text = "Date: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(280, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_saleDateLabel);
            yPos += 25;

            _customerLabel = new XRLabel
            {
                Text = "Customer: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(280, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_customerLabel);
            yPos += 30;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(280, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(280, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Product", "Qty", "Price", "Total" }));
            band.Controls.Add(headerTable);
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(280, 25),
                Font = new Font("Segoe UI", 9)
            };
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "" }));
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 5;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(280, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            _subtotalLabel = new XRLabel
            {
                Text = "Subtotal: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(100, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_subtotalLabel);

            _discountLabel = new XRLabel
            {
                Text = "Discount: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(100, yPos),
                SizeF = new SizeF(100, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_discountLabel);
            yPos += 22;

            _taxLabel = new XRLabel
            {
                Text = "Tax: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(100, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_taxLabel);

            _totalLabel = new XRLabel
            {
                Text = "Total: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(100, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalLabel);
        }

        public async Task PopulateAsync(int saleTempId, CancellationToken cancellationToken = default)
        {
            // For live sale, we work with SaleTemp (draft) data
            var saleDetails = await _salesService!.GetSaleDetailsAsync(saleTempId, cancellationToken) ?? new List<SaleDetail>();

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            decimal subtotal = 0m;
            decimal discount = 0m;
            decimal tax = 0m;

            foreach (var detail in saleDetails)
            {
                var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = product?.Name ?? $"Product {detail.ProductId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = detail.Quantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(detail.UnitPrice), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(detail.LineTotal), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);

                _detailTable?.Rows.Add(row);

                subtotal += detail.LineTotal;
                discount += detail.DiscountAmount;
                tax += detail.TaxAmount;
            }

            var total = subtotal - discount + tax;

            if (_saleDateLabel != null)
                _saleDateLabel.Text = $"Date: {DateTime.Now:yyyy-MM-dd HH:mm}";
            if (_customerLabel != null)
                _customerLabel.Text = "Customer: Walk-in";
            if (_subtotalLabel != null)
                _subtotalLabel.Text = $"Subtotal: {FormatCurrency(subtotal)}";
            if (_discountLabel != null)
                _discountLabel.Text = $"Discount: {FormatCurrency(discount)}";
            if (_taxLabel != null)
                _taxLabel.Text = $"Tax: {FormatCurrency(tax)}";
            if (_totalLabel != null)
                _totalLabel.Text = $"Total: {FormatCurrency(total)}";
        }

        public async Task<byte[]> GenerateSummaryAsync(int saleTempId, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(saleTempId, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
