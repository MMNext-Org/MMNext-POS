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
    /// Purchase Price History Report - historical purchase prices by product.
    /// </summary>
    public class StockPurPriceHistoryReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalEntriesLabel;

        public StockPurPriceHistoryReport(IProductService productService, IPurchaseService purchaseService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStockPurPriceHistory";
            DisplayName = "Purchase Price History Report";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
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

            var companyHeader = CreateCompanyHeader(yPos, 727);
            band.Controls.Add(companyHeader);
            yPos += 85;

            var titleLabel = CreateReportTitle("Purchase Price History Report", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _reportDateLabel = new XRLabel
            {
                Text = "Date Range: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_reportDateLabel);
            yPos += 25;

            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Product", "SKU", "Unit Price", "Qty" }));
            band.Controls.Add(headerTable);
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(727, 25),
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
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            _totalEntriesLabel = new XRLabel
            {
                Text = "Total Price Entries: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalEntriesLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .OrderBy(p => p.PurchaseDate)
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

            int totalEntries = 0;

            foreach (var purchase in purchases)
            {
                var details = await _purchaseService!.GetPurchaseDetailsAsync(purchase.Id, cancellationToken);

                foreach (var detail in details)
                {
                    var product = await _productService!.GetByIdAsync(detail.ProductId, cancellationToken);

                    var row = new XRTableRow { HeightF = 25 };
                    var cell0 = new XRTableCell { Text = purchase.PurchaseDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell1 = new XRTableCell { Text = product?.Name ?? $"Product {detail.ProductId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell2 = new XRTableCell { Text = product?.Sku ?? $"P{detail.ProductId}", TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell3 = new XRTableCell { Text = FormatCurrency(detail.UnitPrice), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                    var cell4 = new XRTableCell { Text = detail.Quantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };

                    row.Cells.Add(cell0);
                    row.Cells.Add(cell1);
                    row.Cells.Add(cell2);
                    row.Cells.Add(cell3);
                    row.Cells.Add(cell4);

                    _detailTable?.Rows.Add(row);

                    totalEntries++;
                }
            }

            if (_totalEntriesLabel != null)
                _totalEntriesLabel.Text = $"Total Price Entries: {totalEntries}";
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
