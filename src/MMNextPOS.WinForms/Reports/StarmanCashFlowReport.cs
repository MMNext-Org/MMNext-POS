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
    /// Starman Cash Flow Report (rptStarCashFlow, T3) - multi-site daily cash flow.
    /// </summary>
    public class StarmanCashFlowReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalOpeningLabel;
        private XRLabel? _totalClosingLabel;

        public StarmanCashFlowReport(IReportService reportService, ILocationService locationService)
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStarCashFlow";
            DisplayName = "Starman Cash Flow Report";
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

            var titleLabel = CreateReportTitle("Starman Cash Flow Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Location", "Opening", "Sales", "Collections", "Payments", "Expenses", "Closing" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "", "", "", "" }));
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

            _totalOpeningLabel = new XRLabel
            {
                Text = "Total Opening: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalOpeningLabel);

            _totalClosingLabel = new XRLabel
            {
                Text = "Total Closing: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalClosingLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var locations = await _locationService!.GetAllAsync(cancellationToken);
            var allRows = new List<StarCashFlowReport>();

            foreach (var location in locations)
            {
                var rows = await _reportService!.GetCashFlowReportsAsync(location.Id, dateFrom, dateTo, cancellationToken);
                if (rows != null)
                    allRows.AddRange(rows);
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

            decimal grandOpening = 0m;
            decimal grandClosing = 0m;

            foreach (var row in allRows.OrderBy(r => r.ReportDate))
            {
                var location = await _locationService!.GetByIdAsync(row.LocationId, cancellationToken);

                var tableRow = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = row.ReportDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = location?.Name ?? $"Loc {row.LocationId}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(row.OpeningBalance), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(row.TotalSales), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(row.TotalCollections), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell5 = new XRTableCell { Text = FormatCurrency(row.TotalPayments), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell6 = new XRTableCell { Text = FormatCurrency(row.TotalExpenses), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell7 = new XRTableCell { Text = FormatCurrency(row.ClosingBalance), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                tableRow.Cells.Add(cell0);
                tableRow.Cells.Add(cell1);
                tableRow.Cells.Add(cell2);
                tableRow.Cells.Add(cell3);
                tableRow.Cells.Add(cell4);
                tableRow.Cells.Add(cell5);
                tableRow.Cells.Add(cell6);
                tableRow.Cells.Add(cell7);

                _detailTable?.Rows.Add(tableRow);

                grandOpening += row.OpeningBalance;
                grandClosing += row.ClosingBalance;
            }

            if (_totalOpeningLabel != null)
                _totalOpeningLabel.Text = $"Total Opening: {FormatCurrency(grandOpening)}";
            if (_totalClosingLabel != null)
                _totalClosingLabel.Text = $"Total Closing: {FormatCurrency(grandClosing)}";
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
