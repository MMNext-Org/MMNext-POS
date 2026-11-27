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
    /// Starman Net Purchase Report (rptStarNetPurchaseReport, T3) - multi-site net purchases.
    /// </summary>
    public class StarmanNetPurchaseReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalPurchasesLabel;
        private XRLabel? _totalDiscountLabel;
        private XRLabel? _totalTaxLabel;
        private XRLabel? _totalNetLabel;

        public StarmanNetPurchaseReport(IPurchaseService purchaseService, ILocationService locationService)
        {
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStarNetPurchaseReport";
            DisplayName = "Starman Net Purchase Report";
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

            var titleLabel = CreateReportTitle("Starman Net Purchase Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Location", "Purchase Count", "Subtotal", "Discount", "Tax", "Net" }));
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

            _totalPurchasesLabel = new XRLabel
            {
                Text = "Total Subtotal: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalPurchasesLabel);

            _totalDiscountLabel = new XRLabel
            {
                Text = "Total Discount: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(150, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalDiscountLabel);

            _totalTaxLabel = new XRLabel
            {
                Text = "Total Tax: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(300, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalTaxLabel);

            _totalNetLabel = new XRLabel
            {
                Text = "Total Net: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(400, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalNetLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allPurchases = await _purchaseService!.GetAllAsync(cancellationToken);
            var purchases = allPurchases
                .Where(p => p.PurchaseDate >= dateFrom && p.PurchaseDate < dateTo.AddDays(1))
                .ToList();

            var byLocation = purchases
                .GroupBy(p => p.LocationId)
                .OrderBy(g => g.Key)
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

            decimal grandSubtotal = 0m;
            decimal grandDiscount = 0m;
            decimal grandTax = 0m;
            decimal grandNet = 0m;

            foreach (var group in byLocation)
            {
                var locationPurchases = group.ToList();
                var location = group.Key.HasValue
                    ? await _locationService!.GetByIdAsync(group.Key.Value, cancellationToken)
                    : null;

                var subtotal = locationPurchases.Sum(p => p.TotalAmount);
                var discount = locationPurchases.Sum(p => p.DiscountAmount);
                var tax = locationPurchases.Sum(p => p.TaxAmount);
                var net = locationPurchases.Sum(p => p.NetAmount);

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = location?.Name ?? "All Locations", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = locationPurchases.Count.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(subtotal), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(discount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(tax), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell5 = new XRTableCell { Text = FormatCurrency(net), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);
                row.Cells.Add(cell5);

                _detailTable?.Rows.Add(row);

                grandSubtotal += subtotal;
                grandDiscount += discount;
                grandTax += tax;
                grandNet += net;
            }

            if (_totalPurchasesLabel != null)
                _totalPurchasesLabel.Text = $"Total Subtotal: {FormatCurrency(grandSubtotal)}";
            if (_totalDiscountLabel != null)
                _totalDiscountLabel.Text = $"Total Discount: {FormatCurrency(grandDiscount)}";
            if (_totalTaxLabel != null)
                _totalTaxLabel.Text = $"Total Tax: {FormatCurrency(grandTax)}";
            if (_totalNetLabel != null)
                _totalNetLabel.Text = $"Total Net: {FormatCurrency(grandNet)}";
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
