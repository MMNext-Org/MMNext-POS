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
    /// Financial Stock Balance Report - stock balance with financial value.
    /// </summary>
    public class FinancialStockBalanceReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _asOfDateLabel;
        private XRLabel? _totalProductsLabel;
        private XRLabel? _totalQuantityLabel;
        private XRLabel? _totalValueLabel;

        public FinancialStockBalanceReport(IProductService productService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptFinancialStockBalance";
            DisplayName = "Financial Stock Balance Report";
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

            var titleLabel = CreateReportTitle("Financial Stock Balance Report", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

            _asOfDateLabel = new XRLabel
            {
                Text = "As of Date: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_asOfDateLabel);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Product", "SKU", "Quantity", "Unit Cost", "Value" }));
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

            _totalProductsLabel = new XRLabel
            {
                Text = "Total Products: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalProductsLabel);

            _totalQuantityLabel = new XRLabel
            {
                Text = "Total Quantity: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(200, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalQuantityLabel);

            _totalValueLabel = new XRLabel
            {
                Text = "Total Value: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(350, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalValueLabel);
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts
                .Where(p => p.IsActive && !p.IsDeleted && p.StockQuantity > 0)
                .OrderBy(p => p.Name)
                .ToList();

            if (_asOfDateLabel != null)
                _asOfDateLabel.Text = $"As of Date: {asOfDate:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            int totalProducts = 0;
            int totalQuantity = 0;
            decimal grandValue = 0m;

            foreach (var product in products)
            {
                totalProducts++;
                totalQuantity += product.StockQuantity;
                var value = product.StockQuantity * product.Price;
                grandValue += value;

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = product.Name, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = product.Sku, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell2 = new XRTableCell { Text = product.StockQuantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(product.Price), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(value), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);

                _detailTable?.Rows.Add(row);
            }

            if (_totalProductsLabel != null)
                _totalProductsLabel.Text = $"Total Products: {totalProducts}";
            if (_totalQuantityLabel != null)
                _totalQuantityLabel.Text = $"Total Quantity: {totalQuantity}";
            if (_totalValueLabel != null)
                _totalValueLabel.Text = $"Total Value: {FormatCurrency(grandValue)}";
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(asOfDate, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
