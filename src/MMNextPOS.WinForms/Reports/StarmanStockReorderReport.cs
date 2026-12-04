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
    /// Starman Stock Reorder Report (rptStarStockReorder, T3) - products below reorder level.
    /// </summary>
    public class StarmanStockReorderReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _asOfDateLabel;
        private XRLabel? _totalProductsLabel;

        public StarmanStockReorderReport(IReportService reportService, ILocationService locationService)
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStarStockReorder";
            DisplayName = "Starman Stock Reorder Report";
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

            var titleLabel = CreateReportTitle("Starman Stock Reorder Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Location", "Product", "Current Stock", "Reorder Level", "Reorder Qty", "Supplier", "Days of Stock" }));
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

            _totalProductsLabel = new XRLabel
            {
                Text = "Total Products: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalProductsLabel);
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<MMNextPOS.Domain.Models.StarReorderReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetReorderReportsAsync(location.Id, asOfDate, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
            }

            if (_asOfDateLabel != null)
                _asOfDateLabel.Text = $"As of Date: {asOfDate:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            foreach (var row in allRows.OrderBy(r => r.ProductName))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);

                var tableRow = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = location?.Name ?? $"Loc {row.LocationId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = row.ProductName, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell2 = new XRTableCell { Text = row.CurrentStock.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell3 = new XRTableCell { Text = row.ReorderLevel.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell4 = new XRTableCell { Text = row.ReorderQuantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell5 = new XRTableCell { Text = row.SupplierName, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell6 = new XRTableCell { Text = row.DaysOfStock.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };

                tableRow.Cells.Add(cell0);
                tableRow.Cells.Add(cell1);
                tableRow.Cells.Add(cell2);
                tableRow.Cells.Add(cell3);
                tableRow.Cells.Add(cell4);
                tableRow.Cells.Add(cell5);
                tableRow.Cells.Add(cell6);

                _detailTable?.Rows.Add(tableRow);
            }

            if (_totalProductsLabel != null)
                _totalProductsLabel.Text = $"Total Products: {allRows.Count}";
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
