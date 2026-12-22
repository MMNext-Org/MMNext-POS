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
    /// Income Expense By Type Report - income and expense grouped by type.
    /// </summary>
    public class IncomeExpenseByTypeReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public IncomeExpenseByTypeReport(ISalesService salesService, IExpenseService expenseService)
            : base(new TableTemplate(
            "Income Expense By Type Report",
            new[]
            {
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
            var allSales = await _salesService!.GetAllAsync(dateFrom, dateTo.AddDays(1), null, null, null, cancellationToken);
            var allExpenses = await _expenseService!.GetAllAsync(cancellationToken);
            var expenses = allExpenses
                .Where(e => e.ExpenseDate >= dateFrom && e.ExpenseDate < dateTo.AddDays(1))
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandIncome = 0m;
            decimal grandExpense = 0m;

            // Income rows (sales)
            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {


                AddRow("Sale", sale.InvoiceNo ?? $"Sale #{sale.Id}", FormatCurrency(sale.TotalAmount));

                grandIncome += sale.TotalAmount;
            }

            // Expense rows
            foreach (var expense in expenses.OrderBy(e => e.ExpenseDate))
            {


                AddRow("Expense", expense.Description ?? "-", FormatCurrency(expense.Amount));

                grandExpense += expense.Amount;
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
