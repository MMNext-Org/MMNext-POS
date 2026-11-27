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
    /// Comparison Sales by Sale Staff Table View Report - staff performance comparison in table format.
    /// </summary>
    public class ComparisonSalesBySaleStaffTableViewReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalStaffLabel;
        private XRLabel? _totalAmountLabel;

        public ComparisonSalesBySaleStaffTableViewReport(ISalesService salesService, ICustomerService customerService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptComparisonSalesBySaleStaffTableView";
            DisplayName = "Comparison Sales by Sale Staff Table View";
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

            var titleLabel = CreateReportTitle("Comparison Sales by Sale Staff Table View", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Rank", "Staff", "Transactions", "Total Amount", "Avg per Sale" }));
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

            _totalStaffLabel = new XRLabel
            {
                Text = "Total Staff: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalStaffLabel);

            _totalAmountLabel = new XRLabel
            {
                Text = "Grand Total: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalAmountLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var sales = allSales.ToList();

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}";

            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 1)
                {
                    _detailTable.Rows.RemoveAt(_detailTable.Rows.Count - 1);
                }
            }

            // Aggregate by staff
            var staffAggregates = new Dictionary<string, (int Transactions, decimal Amount)>();

            foreach (var sale in sales)
            {
                var staffKey = sale.CreatedBy.HasValue ? sale.CreatedBy.Value.ToString() : "Unknown";

                if (staffAggregates.ContainsKey(staffKey))
                {
                    var existing = staffAggregates[staffKey];
                    staffAggregates[staffKey] = (existing.Transactions + 1, existing.Amount + sale.TotalAmount);
                }
                else
                {
                    staffAggregates[staffKey] = (1, sale.TotalAmount);
                }
            }

            var sortedItems = staffAggregates.OrderByDescending(kv => kv.Value.Amount).ToList();

            if (_detailTable != null)
            {
                int rank = 1;
                foreach (var item in sortedItems)
                {
                    var avg = item.Value.Transactions > 0 ? item.Value.Amount / item.Value.Transactions : 0m;
                    var row = new XRTableRow { HeightF = 25 };
                    var cell0 = new XRTableCell { Text = rank++.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell1 = new XRTableCell { Text = item.Key, TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                    var cell2 = new XRTableCell { Text = item.Value.Transactions.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                    var cell3 = new XRTableCell { Text = FormatCurrency(item.Value.Amount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                    var cell4 = new XRTableCell { Text = FormatCurrency(avg), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                    row.Cells.Add(cell0);
                    row.Cells.Add(cell1);
                    row.Cells.Add(cell2);
                    row.Cells.Add(cell3);
                    row.Cells.Add(cell4);

                    _detailTable.Rows.Add(row);
                }
            }

            if (_totalStaffLabel != null)
                _totalStaffLabel.Text = $"Total Staff: {sortedItems.Count}";
            if (_totalAmountLabel != null)
                _totalAmountLabel.Text = $"Grand Total: {FormatCurrency(sortedItems.Sum(i => i.Value.Amount))}";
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
