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
    /// Income Expense Detail Report - detailed income and expense line items.
    /// </summary>
    public class IncomeExpenseDetailReport : TableReportBase
    {
        private readonly IExpenseService _expenseService;

        public IncomeExpenseDetailReport(ISalesService salesService, IExpenseService expenseService)
            : base(new TableTemplate(
            "Income Expense Detail Report",
            new[]
            {
                new TableColumn("Date", 1f, ReportTextAlign.Center),
                new TableColumn("Type", 1f, ReportTextAlign.Center),
                new TableColumn("Reference", 1f, ReportTextAlign.Left),
                new TableColumn("Party", 1f, ReportTextAlign.Left),
                new TableColumn("Amount", 1.2f, ReportTextAlign.Right),
                new TableColumn("Method", 1f, ReportTextAlign.Center)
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
                .OrderBy(e => e.ExpenseDate)
                .ToList();

            AddParameterLine($"Date Range: {dateFrom:yyyy-MM-dd} to {dateTo:yyyy-MM-dd}");


            decimal grandIncome = 0m;
            decimal grandExpense = 0m;

            // Income rows (sales)
            foreach (var sale in allSales.OrderBy(s => s.SaleDate))
            {


                AddRow(sale.SaleDate.ToString("yyyy-MM-dd"), "Sale", sale.InvoiceNo ?? $"Sale #{sale.Id}", sale.Status ?? "Draft", FormatCurrency(sale.TotalAmount), sale.PaymentMethod ?? "Cash");

                grandIncome += sale.TotalAmount;
            }

            // Expense rows
            foreach (var expense in expenses)
            {


                AddRow(expense.ExpenseDate.ToString("yyyy-MM-dd"), "Expense", expense.ExpenseNo, expense.Description ?? "-", FormatCurrency(expense.Amount), expense.PaymentMethod);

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
