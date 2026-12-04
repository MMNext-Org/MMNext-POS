using System;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.Drawing.Printing;
using DevExpress.XtraPrinting;
using DevExpress.XtraReports.UI;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// StarReorder Report – displays reorder level information for products.
    /// </summary>
    public class StarReorderReport : BaseReport
    {
        private readonly IReportService _queryService;
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _historicalSnapshotNoteLabel;
        private XRLabel? _totalProductsLabel;
        private XRLabel? _totalReorderLabel;

        public StarReorderReport(IReportService reportService)
        {
            _queryService = reportService ?? throw new ArgumentNullException(nameof(reportService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptStarReorder";
            DisplayName = "Reorder Level Report";
            PageWidth = 827;  // A4 width
            PageHeight = 1169; // A4 height
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 170 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 100 };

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

            // Company header
            var companyHeader = CreateCompanyHeader(yPos, 827);
            band.Controls.Add(companyHeader);
            yPos += 60;

            // Report title
            var titleLabel = CreateReportTitle("Reorder Level Report", yPos, 827);
            band.Controls.Add(titleLabel);
            yPos += 25;

            // Date parameter
            _reportDateLabel = new XRLabel
            {
                Name = "ReorderReportDateLabel",
                Text = "Filter date (current records only): ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(827, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_reportDateLabel);
            yPos += 25;

            _historicalSnapshotNoteLabel = new XRLabel
            {
                Name = "ReorderHistoricalSnapshotNoteLabel",
                Text = "This filter date does not show historical stock. Historical stock levels cannot be reconstructed.",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.DarkGoldenrod,
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(827, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_historicalSnapshotNoteLabel);
            yPos += 25;

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(827, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            // Table header
            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(827, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Product", "Current Stock", "Reorder Level", "Reorder Qty", "Supplier", "Days of Stock" }));
            band.Controls.Add(headerTable);
        }

        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                Name = "StarReorderDetailTable",
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(827, 25),
                Font = new Font("Segoe UI", 9)
            };
            // Add a placeholder row that is removed before data is populated.
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "", "", "" }));
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 5;

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(827, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            // Summary labels
            _totalProductsLabel = new XRLabel
            {
                Name = "TotalProductsLabel",
                Text = "Total Products: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(250, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalProductsLabel);

            _totalReorderLabel = new XRLabel
            {
                Name = "ProductsNeedingReorderLabel",
                Text = "Products Needing Reorder: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(270, yPos),
                SizeF = new SizeF(350, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalReorderLabel);
        }

        /// <summary>
        /// Generates the report for the specified location and date.
        /// </summary>
        public async Task<byte[]> GenerateReorderReportAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(locationId, asOfDate, cancellationToken);

            using var stream = new MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }

        public async Task PopulateAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            if (locationId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(locationId), "A positive location ID is required for the reorder report.");
            }

            var asOfCalendarDate = asOfDate.Date;
            var filteredReports = await _queryService
                .GetReorderReportsAsync(locationId, asOfCalendarDate, cancellationToken)
                .ConfigureAwait(false);

            var detailTable = _detailTable ?? throw new InvalidOperationException("Report detail table is not initialized.");
            while (detailTable.Rows.Count > 0)
            {
                detailTable.Rows.RemoveAt(detailTable.Rows.Count - 1);
            }

            if (_reportDateLabel != null)
            {
                _reportDateLabel.Text = $"Filter date (current records only): {FormatDate(asOfCalendarDate)}";
            }

            if (filteredReports.Count == 0)
            {
                detailTable.Rows.Add(CreateDetailRow(new[]
                {
                    "No reorder data for selected date",
                    "",
                    "",
                    "",
                    "",
                    ""
                }));
            }

            var totalProducts = 0;
            int totalReorderNeeded = 0;

            foreach (var report in filteredReports)
            {
                // Create a detail row for each product
                detailTable.Rows.Add(CreateDetailRow(new[]
                {
                    report.ProductName,
                    report.CurrentStock.ToString(),
                    report.ReorderLevel.ToString(),
                    report.ReorderQuantity.ToString(),
                    report.SupplierName,
                    report.DaysOfStock.ToString()
                }));

                if (report.CurrentStock < report.ReorderLevel)
                {
                    totalReorderNeeded++;
                }
                totalProducts++;
            }

            // Update footer labels
            if (_totalProductsLabel != null)
                _totalProductsLabel.Text = $"Total Products: {totalProducts}";

            if (_totalReorderLabel != null)
                _totalReorderLabel.Text = $"Products Needing Reorder: {totalReorderNeeded}";

        }
    }
}
