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
    /// Income Expense Report - income and expense by date range.
    /// </summary>
    public class IncomeExpenseReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public IncomeExpenseReport(ISalesService salesService, IExpenseService expenseService)
            : base(new TableTemplate(
            "Income Expense Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Type", 1f, ReportTextAlign.Center),
                new TableColumn("Description", 2.2f, ReportTextAlign.Left),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right)
            }))
        {
            _salesService = salesService ?? throw new ArgumentNullException(nameof(salesService));
            _expenseService = expenseService ?? throw new ArgumentNullException(nameof(expenseService));
        }

        public async Task PopulateAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            BeginPopulate();
            // Income from sales
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);

            // Expense from expense service
            var allExpenses = await _expenseService!.GetAllAsync(cancellationToken);
            var expenses = allExpenses
                .Where(e => e.ExpenseDate >= dateFrom && e.ExpenseDate < dateTo.AddDays(1))
                .OrderBy(e => e.ExpenseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal totalIncome = 0m;
            decimal totalExpense = 0m;

            // Add income rows
            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {


                AddRow(sale.SaleDate.ToString("yyyy-MM-dd"), "Sale", sale.InvoiceNo ?? $"Sale #{sale.Id}", FormatCurrency(sale.TotalAmount));
                totalIncome += sale.TotalAmount;
            }

            // Add expense rows
            foreach (var expense in expenses)
            {


                AddRow(expense.ExpenseDate.ToString("yyyy-MM-dd"), "Expense", expense.Description ?? "-", FormatCurrency(expense.Amount));
                totalExpense += expense.Amount;
            }

            var netPosition = totalIncome - totalExpense;

            AddSummaryLine($"Total Income: {FormatCurrency(totalIncome)}");
            AddSummaryLine($"Total Expense: {FormatCurrency(totalExpense)}");
            AddSummaryLine($"Net Position: {FormatCurrency(netPosition)}");
        }

        public async Task<byte[]> GenerateSummaryAsync(DateTime dateFrom, DateTime dateTo, CancellationToken cancellationToken = default)
        {
            await PopulateAsync(dateFrom, dateTo, cancellationToken);

            return CreateDocument().ToCsvBytes();
        }
    }
}
