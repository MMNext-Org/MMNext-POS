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
    /// Starman Income Expense By Date Report (rptStarIncomeExpenseByDate, T3) - multi-site income vs expense.
    /// </summary>
    public class StarmanIncomeExpenseByDateReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public StarmanIncomeExpenseByDateReport(ISalesService salesService, IExpenseService expenseService, ILocationService locationService)
            : base(new TableTemplate(
            "Starman Income Expense By Date Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Location", 1f, ReportTextAlign.Left),
                new TableColumn("Income", 1f, ReportTextAlign.Right),
                new TableColumn("Expense", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
            _locationService = locationService ?? throw new ArgumentNullException(nameof(locationService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var allExpenses = await _expenseService!.GetAllAsync(cancellationToken);
            var expenses = allExpenses
                .Where(e => e.ExpenseDate >= dateFrom && e.ExpenseDate < dateTo.AddDays(1))
                .ToList();

            // Group income and expense by date + location
            var incomeGroups = allSales
                .GroupBy(s => new { s.SaleDate.Date, s.LocationId })
                .ToList();
            var expenseGroups = expenses
                .GroupBy(e => new { Date = e.ExpenseDate.Date, LocationId = (int?)e.LocationId })
                .ToList();

            var keys = incomeGroups.Select(g => g.Key)
                .Union(expenseGroups.Select(g => new { Date = g.Key.Date, g.Key.LocationId }))
                .Distinct()
                .OrderBy(k => k.Date)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandIncome = 0m;
            decimal grandExpense = 0m;

            foreach (var key in keys)
            {
                var income = allSales.Where(s => s.SaleDate.Date == key.Date && s.LocationId == key.LocationId).Sum(s => s.TotalAmount);
                var expense = expenses.Where(e => e.ExpenseDate.Date == key.Date && e.LocationId == key.LocationId).Sum(e => e.Amount);
                var net = income - expense;

                var location = key.LocationId.HasValue
                    ? await _locationService!.GetByIdAsync(key.LocationId.Value, cancellationToken)
                    : null;



                AddRow(key.Date.ToString("yyyy-MM-dd"), location?.Name ?? "All Locations", FormatCurrency(income), FormatCurrency(expense), FormatCurrency(net));

                grandIncome += income;
                grandExpense += expense;
            }

            AddSummaryLine($"Total Income: {FormatCurrency(grandIncome)}");
            AddSummaryLine($"Total Expense: {FormatCurrency(grandExpense)}");
            AddSummaryLine($"Net Position: {FormatCurrency(grandIncome - grandExpense)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
