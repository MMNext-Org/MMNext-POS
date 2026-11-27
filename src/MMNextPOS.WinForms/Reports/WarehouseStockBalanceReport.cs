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
    /// Warehouse Stock Balance Report (rptWarehouseStockBalance, T3) - stock balance for warehouse sites.
    /// </summary>
    public class WarehouseStockBalanceReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _asOfDateLabel;
        private XRLabel? _totalProductsLabel;
        private XRLabel? _totalValueLabel;

        public WarehouseStockBalanceReport(IProductService productService, ILocationService locationService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptWarehouseStockBalance";
            DisplayName = "Warehouse Stock Balance Report";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 115 };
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

            var titleLabel = CreateReportTitle("Warehouse Stock Balance Report", yPos, 727);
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

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos + 5),
                SizeF = new SizeF(727, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Warehouse", "Product", "SKU", "Quantity", "Value" }));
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

            _totalValueLabel = new XRLabel
            {
                Text = "Total Value: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalValueLabel);
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var warehouses = locations.Where(l => !l.IsHeadquarter).OrderBy(l => l.Name).ToList();

            if (_asOfDateLabel != null)
                _asOfDateLabel.Text = $"As of Date: {asOfDate:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            var allProducts = await _productService!.GetAllAsync(cancellationToken);
            var products = allProducts.Where(p => p.IsActive && !p.IsDeleted && p.StockQuantity > 0).OrderBy(p => p.Name).ToList();

            int totalProducts = 0;
            decimal grandValue = 0m;

            foreach (var warehouse in warehouses.DefaultIfEmpty())
            {
                var warehouseName = warehouse?.Name ?? "All Warehouses";

                foreach (var product in products)
                {
                    var value = product.StockQuantity * product.Price;

                    var row = new XRTableRow { HeightF = 25 };
                    row.Cells.Add(new XRTableCell { Text = warehouseName, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) });
                    row.Cells.Add(new XRTableCell { Text = product.Name, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) });
                    row.Cells.Add(new XRTableCell { Text = product.Sku, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) });
                    row.Cells.Add(new XRTableCell { Text = product.StockQuantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) });
                    row.Cells.Add(new XRTableCell { Text = FormatCurrency(value), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) });

                    _detailTable?.Rows.Add(row);

                    totalProducts++;
                    grandValue += value;
                }
            }

            if (_totalProductsLabel != null)
                _totalProductsLabel.Text = $"Total Products: {totalProducts}";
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
