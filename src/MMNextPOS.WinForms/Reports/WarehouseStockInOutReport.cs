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
    /// Warehouse Stock In/Out Report (rptWarehouseStockInOut, T3) - warehouse stock in and out summary.
    /// </summary>
    public class WarehouseStockInOutReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalInLabel;
        private XRLabel? _totalOutLabel;

        public WarehouseStockInOutReport(IProductService productService, IInventoryService inventoryService, ILocationService locationService)
        {
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _inventoryService = inventoryService ?? throw new ArgumentNullException(nameof(inventoryService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptWarehouseStockInOut";
            DisplayName = "Warehouse Stock In/Out Report";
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

            var titleLabel = CreateReportTitle("Warehouse Stock In/Out Report", yPos, 727);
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

            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos + 5),
                SizeF = new SizeF(727, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Warehouse", "Product", "Direction", "Qty", "Value" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "", "" }));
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

            _totalInLabel = new XRLabel
            {
                Text = "Total In: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalInLabel);

            _totalOutLabel = new XRLabel
            {
                Text = "Total Out: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalOutLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var movements = await _inventoryService!.GetStockMovementsAsync(null, null, cancellationToken);
            var filtered = movements
                .Where(m => m.MovementDate >= dateFrom && m.MovementDate < dateTo.AddDays(1) &&
                            m.MovementTypeEnum.IsStockIncrease() || m.MovementTypeEnum.IsStockDecrease())
                .OrderBy(m => m.MovementDate)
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

            int totalIn = 0;
            int totalOut = 0;

            foreach (var movement in filtered)
            {
                var location = movement.LocationId.HasValue
                    ? await _locationService!.GetByIdAsync(movement.LocationId.Value, cancellationToken)
                    : null;

                var details = await _inventoryService!.GetStockMovementDetailsAsync(movement.Id, cancellationToken);
                var isIncrease = movement.MovementTypeEnum.IsStockIncrease();

                foreach (var d in details)
                {
                    var product = await _productService!.GetByIdAsync(d.ProductId, cancellationToken);

                    var row = new XRTableRow { HeightF = 25 };
                    row.Cells.Add(new XRTableCell { Text = movement.MovementDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) });
                    row.Cells.Add(new XRTableCell { Text = location?.Name ?? "-", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) });
                    row.Cells.Add(new XRTableCell { Text = product?.Name ?? $"Product {d.ProductId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) });
                    row.Cells.Add(new XRTableCell { Text = isIncrease ? "IN" : "OUT", TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) });
                    row.Cells.Add(new XRTableCell { Text = d.Quantity.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) });
                    row.Cells.Add(new XRTableCell { Text = FormatCurrency(d.UnitCost * d.Quantity), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) });

                    _detailTable?.Rows.Add(row);

                    if (isIncrease) totalIn += d.Quantity;
                    else totalOut += d.Quantity;
                }
            }

            if (_totalInLabel != null)
                _totalInLabel.Text = $"Total In: {totalIn}";
            if (_totalOutLabel != null)
                _totalOutLabel.Text = $"Total Out: {totalOut}";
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
