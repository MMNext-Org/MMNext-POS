using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Reports
{
    /// <summary>
    /// Cash Flow Report - shows opening balance, cash inflows/outflows, closing balance.
    /// </summary>
    public class CashFlowReport : TableReportBase
    {
        private List<StarCashFlowReport> _cfReports = new();

        public CashFlowReport(IReportService reportService, ILocationService locationService)
            : base(new TableTemplate(
            "Cash Flow Statement",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Left),
                new TableColumn("Description", 2.2f, ReportTextAlign.Left),
                new TableColumn("Inflow", 1f, ReportTextAlign.Left),
                new TableColumn("Outflow", 1f, ReportTextAlign.Left),
                new TableColumn("Balance", 1.2f, ReportTextAlign.Right)
            }))
        {
            _reportService = reportService ?? throw new ArgumentNullException(nameof(reportService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        /// <summary>
        /// Populates the report with cash flow data.
        /// </summary>
        public async Task PopulateAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            _cfReports = (await _reportService!.GetCashFlowReportsAsync(locationId, fromDate, toDate, cancellationToken)).ToList();

            // Update header
            AddParameterLine($"Period: {FormatDate(fromDate)} to {FormatDate(toDate)}");

            var location = await _locationService!.GetByIdAsync(locationId, cancellationToken);
            AddParameterLine(location != null ? $"Location: {location.Name}" : $"Location ID: {locationId}");
            AddParameterLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

            if (!_cfReports.Any())
                return;

            var report = _cfReports.First();

            // Update footer
            AddSummaryLine($"Opening Balance: {FormatCurrency(report.OpeningBalance)}");
            AddSummaryLine($"Total Sales: {FormatCurrency(report.TotalSales)}");
            AddSummaryLine($"Total Purchases: {FormatCurrency(report.TotalPurchases)}");
            AddSummaryLine($"Total Expenses: {FormatCurrency(report.TotalExpenses)}");
            AddSummaryLine($"Total Collections: {FormatCurrency(report.TotalCollections)}");
            AddSummaryLine($"Total Payments: {FormatCurrency(report.TotalPayments)}");
            AddSummaryLine($"Closing Balance: {FormatCurrency(report.ClosingBalance)}");

            var netCashFlow = report.ClosingBalance - report.OpeningBalance;
            AddSummaryLine($"Net Cash Flow: {FormatCurrency(netCashFlow)}");

            // Build detail rows
            foreach (var cf in _cfReports)
            {
                AddRow(FormatDate(cf.ReportDate), cf.Notes, FormatCurrency(cf.TotalSales + cf.TotalCollections), FormatCurrency(cf.TotalPurchases + cf.TotalExpenses + cf.TotalPayments), FormatCurrency(cf.ClosingBalance));
            }
        }

        public async Task<byte[]> GenerateCashFlowAsync(
            int locationId,
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            await PopulateAsync(locationId, fromDate, toDate, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
