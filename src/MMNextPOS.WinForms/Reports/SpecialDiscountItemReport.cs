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
    /// Special Discount Item Report (rptSpecialDiscountItem, T3) - sale lines with special discounts.
    /// </summary>
    public class SpecialDiscountItemReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalLinesLabel;
        private XRLabel? _totalDiscountLabel;

        public SpecialDiscountItemReport(ISalesService salesService, IProductService productService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptSpecialDiscountItem";
            DisplayName = "Special Discount Item Report";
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

            var titleLabel = CreateReportTitle("Special Discount Item Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Product", "SKU", "Qty", "Unit Price", "Discount", "Line Total" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "", "", "" }));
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

            _totalLinesLabel = new XRLabel
            {
                Text = "Total Discount Lines: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalLinesLabel);

            _totalDiscountLabel = new XRLabel
            {
                Text = "Total Discount: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalDiscountLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var discounted = new List<(DateTime Date, string Name, string Sku, int Qty, decimal UnitPrice, decimal Discount, decimal LineTotal)>();

            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {
                var details = await _salesService!.GetSaleDetailsAsync(sale.Id, cancellationToken);
                foreach (var d in details.Where(d => d.DiscountAmount > 0))
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);
                    discounted.Add((sale.SaleDate, product?.Name ?? $"Product {d.ProductId}", product?.Sku ?? $"P{d.ProductId}",
                        d.Quantity, d.UnitPrice, d.DiscountAmount, d.LineTotal));
                }
            }

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            decimal grandDiscount = 0m;

            foreach (var item in discounted)
            {
                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = item.Date.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = item.Name, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell2 = new XRTableCell { Text = item.Sku, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell3 = new XRTableCell { Text = item.Qty.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(item.UnitPrice), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell5 = new XRTableCell { Text = FormatCurrency(item.Discount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell6 = new XRTableCell { Text = FormatCurrency(item.LineTotal), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);
                row.Cells.Add(cell5);
                row.Cells.Add(cell6);

                _detailTable?.Rows.Add(row);

                grandDiscount += item.Discount;
            }

            if (_totalLinesLabel != null)
                _totalLinesLabel.Text = $"Total Discount Lines: {discounted.Count}";
            if (_totalDiscountLabel != null)
                _totalDiscountLabel.Text = $"Total Discount: {FormatCurrency(grandDiscount)}";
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
