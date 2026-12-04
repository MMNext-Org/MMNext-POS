using System;
using System.Collections.Generic;
using System.Drawing;
using DevExpress.XtraPrinting;
using System.Drawing.Printing;
using DevExpress.Drawing.Printing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Text.Json;
using DevExpress.XtraReports.UI;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Sale History Report - detailed list of sales transactions with filtering.
    /// </summary>
    public class SaleHistoryReport : BaseReport
    {

        // Controls
        private XRLabel _periodLabel = null!;
        private XRLabel _filterLabel = null!;
        private XRTable _detailTable = null!;
        private XRLabel _totalSalesLabel = null!;
        private XRLabel _totalAmountLabel = null!;
        private XRLabel _avgSaleLabel = null!;

        private readonly ISalesReportService _salesReportService;
        private List<Sale> _sales = new();

        public SaleHistoryReport(
            ISalesReportService salesReportService,
            IProductService productService,
            ICustomerService customerService)
        {
            _salesReportService = salesReportService ?? throw new ArgumentNullException(nameof(salesReportService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptSaleHistory";
            DisplayName = "Sale History";
            PageWidth = 827;
            PageHeight = 1169;
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9.75f);

            var headerBand = new ReportHeaderBand { HeightF = 130 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 80 };
            var pageFooterBand = new PageFooterBand { HeightF = 50 };

            Bands.Add(headerBand);
            Bands.Add(detailBand);
            Bands.Add(footerBand);
            Bands.Add(pageFooterBand);

            BuildHeader(headerBand);
            BuildDetail(detailBand);
            BuildFooter(footerBand);
            BuildPageFooter(pageFooterBand);
        }

        private void BuildHeader(ReportHeaderBand band)
        {
            float yPos = 10;
            float width = 727;

            // Company Header
            var companyPanel = CreateCompanyHeader(0, width);
            companyPanel.LocationF = new PointF(0, yPos);
            band.Controls.Add(companyPanel);
            yPos += 90;

            // Report Title
            var titleLabel = CreateReportTitle("Sale History Report", yPos, width);
            band.Controls.Add(titleLabel);
            yPos += 35;

            // Period info
            var paramTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(width, 40),
                Font = new Font("Segoe UI", 9)
            };

            _periodLabel = new XRLabel { Name = "SalesHistoryPeriodLabel", Text = "Period: ", Font = new Font("Segoe UI", 9) };
            _filterLabel = new XRLabel { Name = "SalesHistoryFilterLabel", Text = "Filter: All Sales", Font = new Font("Segoe UI", 9) };

            paramTable.Rows.Add(CreateInfoRow("Period:", _periodLabel));
            paramTable.Rows.Add(CreateInfoRow("Filter:", _filterLabel));

            band.Controls.Add(paramTable);
        }


        private void BuildDetail(DetailBand band)
        {
            _detailTable = new XRTable
            {
                Name = "SalesHistoryDetailTable",
                LocationF = new PointF(0, 0),
                SizeF = new SizeF(727, 25),
                Font = new Font("Segoe UI", 9)
            };
            _detailTable.Rows.Add(CreateHeaderRow(new[] { "Date", "Invoice #", "Customer", "Items", "Payment", "Status", "Total" }));
            band.Controls.Add(_detailTable);
        }

        private void BuildFooter(ReportFooterBand band)
        {
            float yPos = 10;
            float width = 727;
            float rightAlign = width - 300;

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(width, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            // Summary
            var summaryTable = new XRTable
            {
                LocationF = new PointF(rightAlign, yPos),
                SizeF = new SizeF(300, 70),
                Font = new Font("Segoe UI", 9)
            };

            _totalSalesLabel = new XRLabel { Name = "SalesHistoryTotalTransactionsLabel", Text = "Total Transactions: ", Font = new Font("Segoe UI", 9) };
            _totalAmountLabel = new XRLabel { Name = "SalesHistoryPostedRevenueLabel", Text = "Posted Sales Revenue: ", Font = new Font("Segoe UI", 9, FontStyle.Bold) };
            _avgSaleLabel = new XRLabel { Name = "SalesHistoryAveragePostedSaleLabel", Text = "Average Posted Sale: ", Font = new Font("Segoe UI", 9) };

            summaryTable.Rows.Add(CreateInfoRow("Total Transactions:", _totalSalesLabel));
            summaryTable.Rows.Add(CreateInfoRow("Posted Sales Revenue:", _totalAmountLabel));
            summaryTable.Rows.Add(CreateTotalRow("Average Posted Sale:", _avgSaleLabel));

            band.Controls.Add(summaryTable);
        }

        private void BuildPageFooter(PageFooterBand band)
        {
            var pageInfo = new XRPageInfo
            {
                Format = "Page {0} of {1}",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.Gray,
                LocationF = new PointF(0, 10),
                SizeF = new SizeF(350, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(pageInfo);

            var printDate = new XRLabel
            {
                Text = $"Printed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
                Font = new Font("Segoe UI", 8),
                ForeColor = Color.Gray,
                LocationF = new PointF(377, 10),
                SizeF = new SizeF(350, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(printDate);
        }

        /// <summary>
        /// Populates the report with sale history data.
        /// </summary>
        public async Task PopulateAsync(
            DateTime fromDate,
            DateTime toDate,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            var reportBytes = await _salesReportService
                .GenerateSalesHistoryReportAsync(customerId, fromDate, toDate, status, locationId, cancellationToken);
            using var report = JsonDocument.Parse(reportBytes);
            var reportData = report.RootElement;
            _sales = reportData.GetProperty("Sales")
                .EnumerateArray()
                .Select(row => new Sale
                {
                    Id = row.GetProperty("SaleId").GetInt32(),
                    InvoiceNo = row.GetProperty("InvoiceNo").GetString(),
                    SaleDate = row.GetProperty("SaleDate").GetDateTime(),
                    CustomerId = row.GetProperty("CustomerId").ValueKind == JsonValueKind.Null
                        ? null
                        : row.GetProperty("CustomerId").GetInt32(),
                    TotalAmount = row.GetProperty("TotalAmount").GetDecimal(),
                    Status = row.GetProperty("Status").GetString()
                })
                .ToList();

            // Update header
            var reportFromDate = reportData.GetProperty("FromDate").GetDateTime();
            var reportToDate = reportData.GetProperty("ToDate").GetDateTime();
            _periodLabel.Text = $"Period: {FormatDate(reportFromDate)} to {FormatDate(reportToDate)} UTC";
            var filters = new List<string>();
            if (customerId.HasValue) filters.Add($"Customer ID: {customerId.Value}");
            if (!string.IsNullOrWhiteSpace(status)) filters.Add($"Status: {status}");
            if (locationId.HasValue) filters.Add($"Location ID: {locationId.Value}");
            _filterLabel.Text = $"Filter: {(filters.Any() ? string.Join(", ", filters) : "All Sales")}; maximum 50 listed rows";

            // Populate detail rows
            foreach (var sale in _sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId is > 0 ? await _customerService!.GetByIdAsync(sale.CustomerId.Value, cancellationToken) : null;
                var row = CreateDetailRow(new[]
                {
                    FormatDateTime(sale.SaleDate),
                    string.IsNullOrWhiteSpace(sale.InvoiceNo) ? $"Sale #{sale.Id}" : sale.InvoiceNo,
                    customer?.Name ?? "Walk-in",
                    "N/A", // Would need item count
                    "N/A", // Payment method not yet tracked on Sale model
                    sale.Status ?? "Open", // Sale model now has Status field
                    FormatCurrency(sale.TotalAmount)
                });
                _detailTable.Rows.Add(row);
            }

            // Update footer
            var totalSales = reportData.GetProperty("TotalSales").GetInt32();
            var postedSalesCount = reportData.GetProperty("PostedSalesCount").GetInt32();
            var totalRevenue = reportData.GetProperty("TotalRevenue").GetDecimal();
            _totalSalesLabel.Text = $"Total Transactions: {totalSales}";
            _totalAmountLabel.Text = FormatCurrency(totalRevenue);
            _avgSaleLabel.Text = FormatCurrency(postedSalesCount == 0 ? 0m : totalRevenue / postedSalesCount);
        }

        public async Task<byte[]> GenerateSaleHistoryAsync(
            DateTime fromDate,
            DateTime toDate,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(fromDate, toDate, customerId, status, locationId, cancellationToken);

            using var stream = new System.IO.MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
