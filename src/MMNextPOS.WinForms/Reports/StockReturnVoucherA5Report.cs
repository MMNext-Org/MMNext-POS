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
    /// Stock Return Voucher A5 Report - A5 format stock return document.
    /// </summary>
    public class StockReturnVoucherA5Report : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalReturnsLabel;
        private XRLabel? _totalAmountLabel;

        public StockReturnVoucherA5Report(IProductService productService, IPurchaseReturnService purchaseReturnService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _purchaseReturnService = purchaseReturnService ?? throw new ArgumentNullException(nameof(purchaseReturnService));

            InitializeReport();
        }

        private readonly IPurchaseReturnService _purchaseReturnService;

        private void InitializeReport()
        {
            Name = "rptStockReturnVoucherA5";
            DisplayName = "Stock Return Voucher (A5)";
            PageWidth = 583;
            PageHeight = 827;
            Margins = new Margins(40, 40, 40, 40);
            PaperKind = DXPaperKind.A5;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 140 };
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

            var companyHeader = CreateCompanyHeader(yPos, 503);
            band.Controls.Add(companyHeader);
            yPos += 85;

            var titleLabel = CreateReportTitle("Stock Return Voucher (A5)", yPos, 503);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _reportDateLabel = new XRLabel
            {
                Text = "Voucher Date: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(503, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_reportDateLabel);
            yPos += 25;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(503, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(503, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Return #", "Supplier", "Qty", "Amount" }));
            band.Controls.Add(headerTable);
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(503, 25),
                Font = new Font("Segoe UI", 9)
            };
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "" }));
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 5;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(503, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            _totalReturnsLabel = new XRLabel
            {
                Text = "Total Returns: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalReturnsLabel);

            _totalAmountLabel = new XRLabel
            {
                Text = "Total Amount: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(150, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalAmountLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allReturns = await _purchaseReturnService!.GetAllAsync(cancellationToken);
            var returns = allReturns
                .Where(r => r.ReturnDate >= dateFrom && r.ReturnDate < dateTo.AddDays(1))
                .OrderBy(r => r.ReturnDate)
                .ToList();

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            int totalReturns = 0;
            decimal grandAmount = 0m;

            foreach (var ret in returns)
            {
                var details = await _purchaseReturnService!.GetPurchaseReturnDetailsAsync(ret.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                    var row = new XRTableRow { HeightF = 25 };
                    var cell0 = new XRTableCell { Text = ret.ReturnDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell1 = new XRTableCell { Text = ret.ReturnNo, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell2 = new XRTableCell { Text = ret.SupplierId > 0 ? $"Supp {ret.SupplierId}" : "-", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell3 = new XRTableCell { Text = detail.Quantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell4 = new XRTableCell { Text = FormatCurrency(detail.LineTotal), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                    row.Cells.Add(cell0);
                    row.Cells.Add(cell1);
                    row.Cells.Add(cell2);
                    row.Cells.Add(cell3);
                    row.Cells.Add(cell4);

                    _detailTable?.Rows.Add(row);

                    totalReturns++;
                    grandAmount += detail.LineTotal;
                }
            }

            if (_totalReturnsLabel != null)
                _totalReturnsLabel.Text = $"Total Returns: {totalReturns}";
            if (_totalAmountLabel != null)
                _totalAmountLabel.Text = $"Total Amount: {FormatCurrency(grandAmount)}";
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
