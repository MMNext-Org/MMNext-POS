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
    /// Comparison Of Income Expense Report - income vs expense side by side.
    /// </summary>
    public class ComparisonOfIncomeExpenseReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public ComparisonOfIncomeExpenseReport(ISalesService salesService, IExpenseService expenseService)
            : base(new TableTemplate(
            "Comparison Of Income Expense Report",
            new[]
            {
                new TableColumn("Month", 1f, ReportTextAlign.Center),
                new TableColumn("Income", 1f, ReportTextAlign.Right),
                new TableColumn("Expense", 1f, ReportTextAlign.Right),
                new TableColumn("Net", 1f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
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

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandIncome = 0m;
            decimal grandExpense = 0m;

            foreach (var month in allMonths)
            {
                var income = monthlyIncome.TryGetValue(month, out var i) ? i : 0m;
                var expense = monthlyExpense.TryGetValue(month, out var e) ? e : 0m;
                var net = income - expense;



                AddRow(month.ToString("yyyy-MM"), FormatCurrency(income), FormatCurrency(expense), FormatCurrency(net));

                grandIncome += income;
                grandExpense += expense;
            }

            var netPosition = grandIncome - grandExpense;

            AddSummaryLine($"Total Income: {FormatCurrency(grandIncome)}");
            AddSummaryLine($"Total Expense: {FormatCurrency(grandExpense)}");
            AddSummaryLine($"Net Position: {FormatCurrency(netPosition)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
