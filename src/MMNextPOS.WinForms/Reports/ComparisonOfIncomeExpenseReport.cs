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
    /// Comparison Of Income Expense Report - income vs expense side by side.
    /// </summary>
    public class ComparisonOfIncomeExpenseReport : BaseReport
    {
        private XRTable? _detailTable;
        private XRLabel? _reportDateLabel;
        private XRLabel? _totalIncomeLabel;
        private XRLabel? _totalExpenseLabel;
        private XRLabel? _netPositionLabel;

        public ComparisonOfIncomeExpenseReport(ISalesService salesService, IExpenseService expenseService)
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));

            InitializeReport();
        }

        private readonly IExpenseService _expenseService;

        private void InitializeReport()
        {
            Name = "rptComparisonOfIncomeExpense";
            DisplayName = "Comparison Of Income Expense Report";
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

            var titleLabel = CreateReportTitle("Comparison Of Income Expense Report", yPos, 727);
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
            headerTable.Rows.Add(CreateHeaderRow(new[] { "Month", "Income", "Expense", "Net" }));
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
            _detailTable.Rows.Add(CreateDetailRow(new[] { "", "", "", "" }));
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

            _totalIncomeLabel = new XRLabel
            {
                Text = "Total Income: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(0, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleLeft
            };
            band.Controls.Add(_totalIncomeLabel);

            _totalExpenseLabel = new XRLabel
            {
                Text = "Total Expense: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(150, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_totalExpenseLabel);

            _netPositionLabel = new XRLabel
            {
                Text = "Net Position: ",
                Font = new Font("Segoe UI", 10, FontStyle.Bold),
                LocationF = new PointF(300, yPos),
                SizeF = new SizeF(150, 22),
                TextAlignment = TextAlignment.MiddleRight
            };
            band.Controls.Add(_netPositionLabel);
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var allExpenses = await _expenseService!.GetAllAsync(cancellationToken);
            var expenses = allExpenses
                .Where(e => e.ExpenseDate >= dateFrom && e.ExpenseDate < dateTo.AddDays(1))
                .ToList();

            var monthlyIncome = allSales
                .GroupBy(s => new DateTime(s.SaleDate.Year, s.SaleDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(s => s.TotalAmount));

            var monthlyExpense = expenses
                .GroupBy(e => new DateTime(e.ExpenseDate.Year, e.ExpenseDate.Month, 1))
                .ToDictionary(g => g.Key, g => g.Sum(e => e.Amount));

            var allMonths = monthlyIncome.Keys
                .Union(monthlyExpense.Keys)
                .OrderBy(m => m)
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

            decimal grandIncome = 0m;
            decimal grandExpense = 0m;

            foreach (var month in allMonths)
            {
                var income = monthlyIncome.TryGetValue(month, out var i) ? i : 0m;
                var expense = monthlyExpense.TryGetValue(month, out var e) ? e : 0m;
                var net = income - expense;

                var row = new XRTableRow { HeightF = 25 };
                var cell0 = new XRTableCell { Text = month.ToString("yyyy-MM"), TextAlignment = TextAlignment.MiddleCenter, Padding = new PaddingInfo(3) };
                var cell1 = new XRTableCell { Text = FormatCurrency(income), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell2 = new XRTableCell { Text = FormatCurrency(expense), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };
                var cell3 = new XRTableCell { Text = FormatCurrency(net), TextAlignment = TextAlignment.MiddleRight, Padding = new PaddingInfo(3, 10, 3, 3) };

                row.Cells.Add(cell0);
                row.Cells.Add(cell1);
                row.Cells.Add(cell2);
                row.Cells.Add(cell3);

                _detailTable?.Rows.Add(row);

                grandIncome += income;
                grandExpense += expense;
            }

            var netPosition = grandIncome - grandExpense;

            if (_totalIncomeLabel != null)
                _totalIncomeLabel.Text = $"Total Income: {FormatCurrency(grandIncome)}";
            if (_totalExpenseLabel != null)
                _totalExpenseLabel.Text = $"Total Expense: {FormatCurrency(grandExpense)}";
            if (_netPositionLabel != null)
                _netPositionLabel.Text = $"Net Position: {FormatCurrency(netPosition)}";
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
