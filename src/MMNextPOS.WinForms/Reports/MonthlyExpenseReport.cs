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
    /// Monthly Expense Report - monthly expense breakdown.
    /// </summary>
    public class MonthlyExpenseReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public MonthlyExpenseReport(IExpenseService expenseService)
            : base(new TableTemplate(
            "Monthly Expense Report",
            new[]
            {
                new TableColumn("Month", 1f, ReportTextAlign.Center),
                new TableColumn("Expense Count", 0.9f, ReportTextAlign.Center),
                new TableColumn("Expense Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            var allExpenses = await _expenseService!.GetAllAsync(cancellationToken);
            var expenses = allExpenses
                .Where(e => e.ExpenseDate >= dateFrom && e.ExpenseDate < dateTo.AddDays(1))
                .OrderBy(e => e.ExpenseDate)
                .ToList();

            var monthly = expenses
                .GroupBy(e => new DateTime(e.ExpenseDate.Year, e.ExpenseDate.Month, 1))
                .OrderBy(g => g.Key)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandExpense = 0m;

            foreach (var group in monthly)
            {
                var monthExpenses = group.ToList();
                var expense = monthExpenses.Sum(e => e.Amount);



                AddRow(group.Key.ToString("yyyy-MM"), monthExpenses.Count.ToString(), FormatCurrency(expense));

                grandExpense += expense;
            }

            AddSummaryLine($"Total Months: {monthly.Count}");
            AddSummaryLine($"Total Expense: {FormatCurrency(grandExpense)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
