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
    /// Supplier Ageing Report - supplier payables bucketed into age ranges.
    /// </summary>
    public class SupplierAgeingReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _asOfDateLabel;
        private XRLabel? _totalCurrentLabel;
        private XRLabel? _total30Label;
        private XRLabel? _total60Label;
        private XRLabel? _total90Label;
        private XRLabel? _totalGrandLabel;

        public SupplierAgeingReport(IOutstandingService outstandingService, ISupplierService supplierService)
        {
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _supplierService = supplierService ?? throw new ArgumentNullException(nameof(supplierService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "RptSupAging";
            DisplayName = "Supplier Ageing Report";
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

            var titleLabel = CreateReportTitle("Supplier Ageing Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Supplier", "Current", "1-30 Days", "31-60 Days", "61-90 Days", "90+ Days", "Total" }));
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

            _totalCurrentLabel = new XRLabel
            {
                Text = "Current: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalCurrentLabel);

            _total30Label = new XRLabel
            {
                Text = "1-30 Days: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(100, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_total30Label);

            _total60Label = new XRLabel
            {
                Text = "31-60 Days: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(200, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_total60Label);

            _total90Label = new XRLabel
            {
                Text = "61-90 Days: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(300, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_total90Label);

            _totalGrandLabel = new XRLabel
            {
                Text = "Total: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(400, yPos),
                SizeF = new SizeF(100, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalGrandLabel);
        }

        public async Task PopulateAsync(DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            var outstandings = await _outstandingService!.GetAllSupplierOutstandingAsync(cancellationToken);
            var suppliers = outstandings
                .GroupBy(o => o.SupplierId)
                .OrderBy(g => g.Key)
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

            decimal grandCurrent = 0m;
            decimal grand30 = 0m;
            decimal grand60 = 0m;
            decimal grand90 = 0m;
            decimal grandTotal = 0m;

            foreach (var group in suppliers)
            {
                var supplier = await _supplierService!.GetByIdAsync(group.Key, cancellationToken);
                var items = group.Where(o => o.TransactionDate <= asOfDate && o.Balance > 0).ToList();

                if (items.Count == 0) continue;

                decimal current = 0m, d30 = 0m, d60 = 0m, d90 = 0m;

                foreach (var item in items)
                {
                    var days = (asOfDate - item.TransactionDate).Days;
                    var balance = item.Balance;

                    if (days <= 0) current += balance;
                    else if (days <= 30) d30 += balance;
                    else if (days <= 60) d60 += balance;
                    else if (days <= 90) d90 += balance;
                    else // No 90+ bucket in this version; treat as 60+
                        d60 += balance;
                }

                var total = current + d30 + d60 + d90;

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = supplier?.Name ?? $"Supplier #{group.Key}", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell1 = new XRTableCell { Text = FormatCurrency(current), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(d30), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(d60), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell4 = new XRTableCell { Text = FormatCurrency(d90), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell5 = new XRTableCell { Text = "0.00", TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell6 = new XRTableCell { Text = FormatCurrency(total), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);
                row.Cells.Add(cell5);
                row.Cells.Add(cell6);

                _detailTable?.Rows.Add(row);

                grandCurrent += current;
                grand30 += d30;
                grand60 += d60;
                grand90 += d90;
                grandTotal += total;
            }

            if (_totalCurrentLabel != null)
                _totalCurrentLabel.Text = $"Current: {FormatCurrency(grandCurrent)}";
            if (_total30Label != null)
                _total30Label.Text = $"1-30 Days: {FormatCurrency(grand30)}";
            if (_total60Label != null)
                _total60Label.Text = $"31-60 Days: {FormatCurrency(grand60)}";
            if (_total90Label != null)
                _total90Label.Text = $"61-90 Days: {FormatCurrency(grand90)}";
            if (_totalGrandLabel != null)
                _totalGrandLabel.Text = $"Total: {FormatCurrency(grandTotal)}";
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
