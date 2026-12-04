using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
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
    /// Daily Sale Summary Report - simple list of sales for a date with totals.
    /// </summary>
    public class DailySaleSummaryReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalSalesLabel;
        private XRLabel? _totalAmountLabel;
        private XRLabel? _totalItemsLabel;
        private XRLabel? _cashAmountLabel;
        private XRLabel? _otherPaidAmountLabel;
        private XRLabel? _creditAmountLabel;
        private XRLabel? _returnsAmountLabel;
        private XRLabel? _reversalsAmountLabel;

        public DailySaleSummaryReport(ISalesService salesService, IProductService productService, ICustomerService customerService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _productService = productService ?? throw new ArgumentNullException(nameof(productService));
            _customerService = customerService ?? throw new ArgumentNullException(nameof(customerService));

            InitializeReport();
        }

        private void InitializeReport()
        {
            Name = "rptDailySaleSummary";
            DisplayName = "Daily Sale Summary";
            PageWidth = 827;  // A4 width
            PageHeight = 1169; // A4 height
            Margins = new Margins(50, 50, 50, 50);
            PaperKind = DXPaperKind.A4;
            Font = new Font("Segoe UI", 9);

            var headerBand = new ReportHeaderBand { HeightF = 120 };
            var detailBand = new DetailBand { HeightF = 25 };
            var footerBand = new ReportFooterBand { HeightF = 170 };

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
            var companyHeader = CreateCompanyHeader(yPos, 727);
            band.Controls.Add(companyHeader);
            yPos += 85;

            // Report title
            var titleLabel = CreateReportTitle("Daily Sale Summary", yPos, 727);
            band.Controls.Add(titleLabel);
            yPos += 35;

            // Report date parameter
            _reportDateLabel = new XRLabel
            {
                Text = "Date: ",
                Font = new Font("Segoe UI", 10),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_reportDateLabel);
            yPos += 25;

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 5;

            // Column headers
            var headerTable = new XRTable
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 25)
            };
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Sale #", "Time", "Customer", "Items", "Payment", "Total" }));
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

            // Separator
            var sep = new XRLine
            {
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(727, 2),
                ForeColor = Color.Black
            };
            band.Controls.Add(sep);
            yPos += 10;

            // Summary totals
            _totalSalesLabel = new XRLabel
            {
                Text = "Total Sales: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalSalesLabel);

            _totalAmountLabel = new XRLabel
            {
                Text = "Total Amount: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalAmountLabel);
            yPos += 25;

            _totalItemsLabel = new XRLabel
            {
                Text = "Transactions: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalItemsLabel);

            _cashAmountLabel = new XRLabel
            {
                Text = "Cash: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_cashAmountLabel);
            yPos += 22;

            _otherPaidAmountLabel = new XRLabel
            {
                Text = "Other paid: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_otherPaidAmountLabel);
            yPos += 22;

            _creditAmountLabel = new XRLabel
            {
                Text = "Balance due: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_creditAmountLabel);
            yPos += 22;

            _returnsAmountLabel = new XRLabel
            {
                Text = "Returns processed: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_returnsAmountLabel);

            _reversalsAmountLabel = new XRLabel
            {
                Text = "Ledger reversals: ",
                Font = new Font("Segoe UI", 9),
                LocationF = new PointF(220, yPos),
                SizeF = new SizeF(200, 20),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_reversalsAmountLabel);
        }

        /// <summary>
        /// Populates the report with sales data for a specific date.
        /// </summary>
        public async Task PopulateAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            var fromDate = reportDate.Date;
            var toDate = fromDate.AddDays(1);
            var allSales = await _salesService!.GetAllAsync(fromDate, toDate, null, null, null, cancellationToken);
            var sales = allSales
                .Where(s => s.SaleDate >= fromDate && s.SaleDate < toDate
                    && DailySalesSummaryCalculator.IsPostedSaleStatus(s.Status))
                .ToList();
            var dayPayments = await _salesService.GetPaymentHistoryByDateRangeAsync(fromDate, toDate, cancellationToken);
            var dayReturns = await _salesService.GetSalesReturnsByDateRangeAsync(fromDate, toDate, cancellationToken);
            var summary = DailySalesSummaryCalculator.Calculate(fromDate, sales, dayPayments, dayReturns);

            if (_reportDateLabel != null)
                _reportDateLabel.Text = $"Date: {fromDate:yyyy-MM-dd}";

            // Clear previous detail rows; column headings live in the report header.
            if (_detailTable != null)
            {
                while (_detailTable.Rows.Count > 0)
                {
                    _detailTable.Rows.RemoveAt(0);
                }
            }

            int totalItems = 0;

            foreach (var sale in sales.OrderBy(s => s.SaleDate))
            {
                var customer = sale.CustomerId is > 0
                    ? await _customerService!.GetByIdAsync(sale.CustomerId.Value, cancellationToken)
                    : null;

                var saleDetails = await _salesService.GetSaleDetailsAsync(sale.Id, cancellationToken);
                int itemCount = saleDetails.Sum(d => d.Quantity);
                totalItems += itemCount;

                decimal saleAmount = sale.TotalAmount;
                var receiptsOnSaleDate = DailySalesSummaryCalculator.GetPostedReceiptsForSaleOnDate(sale.Id, fromDate, dayPayments);
                var netPaidOnSaleDate = receiptsOnSaleDate.Sum(payment => payment.Amount);
                var returnsOnSaleDate = DailySalesSummaryCalculator.GetPostedReturnAmountForSaleOnDate(sale.Id, fromDate, dayReturns);
                var amountDue = Math.Max(0m, saleAmount - netPaidOnSaleDate - returnsOnSaleDate);
                var paymentMethods = receiptsOnSaleDate
                    .Select(payment => payment.Method?.Trim())
                    .Where(method => !string.IsNullOrWhiteSpace(method))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var paymentType = paymentMethods.Count == 0
                    ? "No receipt on sale date"
                    : string.Join(", ", paymentMethods);
                if (returnsOnSaleDate > 0m)
                    paymentType += $"; returns {FormatCurrency(returnsOnSaleDate)}";
                if (amountDue > 0m)
                    paymentType += $" + Credit/on account ({FormatCurrency(amountDue)})";

                var sameDayReversals = dayPayments
                    .Where(payment => payment.SaleId == sale.Id
                        && payment.Amount < 0m
                        && string.Equals(payment.Status, "Reversed", StringComparison.OrdinalIgnoreCase))
                    .Sum(payment => Math.Abs(payment.Amount));
                if (sameDayReversals > 0m)
                    paymentType += $"; ledger reversal {FormatCurrency(sameDayReversals)}";

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = sale.Id.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = sale.SaleDate.ToString("HH:mm"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell2 = new XRTableCell { Text = customer?.Name ?? "Walk-in", TextAlignment = TextAlignment.MiddleLeft, Padding = new PaddingInfo(5, 3, 3, 3) };
                var cell3 = new XRTableCell { Text = itemCount.ToString(), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell4 = new XRTableCell { Text = paymentType, TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell5 = new XRTableCell { Text = FormatCurrency(saleAmount), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);
                row.Cells.Add(cell4);
                row.Cells.Add(cell5);

                _detailTable?.Rows.Add(row);
            }

            if (_totalSalesLabel != null)
                _totalSalesLabel.Text = $"Total Sales: {summary.SalesCount}";
            if (_totalAmountLabel != null)
                _totalAmountLabel.Text = $"Total Amount: {FormatCurrency(summary.GrossSales)}";
            if (_totalItemsLabel != null)
                _totalItemsLabel.Text = $"Items sold: {totalItems}";
            if (_cashAmountLabel != null)
                _cashAmountLabel.Text = $"Cash receipts: {FormatCurrency(summary.CashReceipts)}";
            if (_otherPaidAmountLabel != null)
                _otherPaidAmountLabel.Text = $"Other receipts: {FormatCurrency(summary.OtherReceipts)}";
            if (_creditAmountLabel != null)
                _creditAmountLabel.Text = $"Balance due on sales opened today: {FormatCurrency(summary.BalanceDueForSalesOpenedToday)}";
            if (_returnsAmountLabel != null)
                _returnsAmountLabel.Text = $"Returns processed: {FormatCurrency(summary.ReturnsProcessed)}";
            if (_reversalsAmountLabel != null)
                _reversalsAmountLabel.Text = $"Ledger reversals: {FormatCurrency(summary.LedgerOnlyPaymentReversals)}";
        }

        /// <summary>
        /// Generates the daily sale summary as PDF bytes.
        /// </summary>
        public async Task<byte[]> GenerateSummaryAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(reportDate, cancellationToken);

            using var stream = new System.IO.MemoryStream();
            this.ExportToPdf(stream);
            return stream.ToArray();
        }

    }
}
