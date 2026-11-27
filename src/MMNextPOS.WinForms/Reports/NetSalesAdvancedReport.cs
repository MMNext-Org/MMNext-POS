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
    /// Advanced Net Sales Report - net sales with payment breakdown.
    /// </summary>
    public class NetSalesAdvancedReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalSalesLabel;
        private XRLabel? _totalCashLabel;
        private XRLabel? _totalCardLabel;
        private XRLabel? _totalCreditLabel;

        public NetSalesAdvancedReport(ISalesService salesService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptNetSalesAdvanced";
            DisplayName = "Advanced Net Sales Report";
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

            var titleLabel = CreateReportTitle("Advanced Net Sales Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Invoice #", "Net Amount", "Paid", "Method", "Status" }));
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

            _totalSalesLabel = new XRLabel
            {
                Text = "Total Net: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalSalesLabel);

            _totalCashLabel = new XRLabel
            {
                Text = "Total Cash: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(150, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalCashLabel);

            _totalCardLabel = new XRLabel
            {
                Text = "Total Card: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(300, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalCardLabel);

            _totalCreditLabel = new XRLabel
            {
                Text = "Total Credit: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(450, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalCreditLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.OrderBy(s => s.SaleDate).ToList();

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            decimal grandNet = 0m;
            decimal grandCash = 0m;
            decimal grandCard = 0m;
            decimal grandCredit = 0m;

            foreach (var sale in sales)
            {
                var method = sale.PaymentMethod ?? "Cash";
                var isCash = string.Equals(method, "Cash", StringComparison.OrdinalIgnoreCase);
                var isCard = string.Equals(method, "Card", StringComparison.OrdinalIgnoreCase);

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = sale.SaleDate.ToString("yyyy-MM-dd"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = sale.InvoiceNo ?? $"Sale #{sale.Id}", TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(sale.NetAmount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(sale.PaidAmount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell4 = new XRTableCell { Text = method, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell5 = new XRTableCell { Text = sale.Status ?? "Draft", TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);
                row.Cells.Add(cell5);

                _detailTable?.Rows.Add(row);

                grandNet += sale.NetAmount;

                if (isCash)
                    grandCash += sale.PaidAmount;
                else if (isCard)
                    grandCard += sale.PaidAmount;
                else
                    grandCredit += sale.PaidAmount;
            }

            if (_totalSalesLabel != null)
                _totalSalesLabel.Text = $"Total Net: {FormatCurrency(grandNet)}";
            if (_totalCashLabel != null)
                _totalCashLabel.Text = $"Total Cash: {FormatCurrency(grandCash)}";
            if (_totalCardLabel != null)
                _totalCardLabel.Text = $"Total Card: {FormatCurrency(grandCard)}";
            if (_totalCreditLabel != null)
                _totalCreditLabel.Text = $"Total Credit: {FormatCurrency(grandCredit)}";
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
