using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class ExpenseSummaryService : IExpenseSummaryService
    {
        private readonly IExpenseRepository _expenseRepo;
        private readonly IExpenseTypeRepository _expenseTypeRepo;
        private readonly IUserSession _userSession;

        public ExpenseSummaryService(
            IExpenseRepository expenseRepo,
            IExpenseTypeRepository expenseTypeRepo,
            IUserSession userSession)
        {
            _expenseRepo = expenseRepo ?? throw new ArgumentNullException(nameof(expenseRepo));
            _expenseTypeRepo = expenseTypeRepo ?? throw new ArgumentNullException(nameof(expenseTypeRepo));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public async Task<MonthlyExpenseSummary> GetMonthlySummaryAsync(int year, int month, CancellationToken cancellationToken = default)
        {
            EnsureCanReadSummary();
            var startDate = new DateTime(year, month, 1);
            var endExclusive = startDate.AddMonths(1);

            var allExpenses = await _expenseRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var monthlyExpenses = allExpenses
                .Where(e => e.ExpenseDate >= startDate && e.ExpenseDate < endExclusive && e.Status == "Active")
                .ToList();

            var expenseTypes = (await _expenseTypeRepo.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(t => t.Id, t => t);

            return BuildMonthlySummary(year, month, monthlyExpenses, expenseTypes);
        }

        public async Task<IReadOnlyList<MonthlyExpenseSummary>> GetYearlySummaryAsync(int year, CancellationToken cancellationToken = default)
        {
            EnsureCanReadSummary();
            var startDate = new DateTime(year, 1, 1);
            var endExclusive = startDate.AddYears(1);
            var allExpenses = await _expenseRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var expensesByMonth = allExpenses
                .Where(e => e.ExpenseDate >= startDate && e.ExpenseDate < endExclusive && e.Status == "Active")
                .GroupBy(e => e.ExpenseDate.Month)
                .ToDictionary(group => group.Key, group => group.ToList());
            var expenseTypes = (await _expenseTypeRepo.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .ToDictionary(type => type.Id, type => type);

            var summaries = new List<MonthlyExpenseSummary>(12);
            for (int month = 1; month <= 12; month++)
            {
                IEnumerable<Expense> monthlyExpenses = expensesByMonth.TryGetValue(month, out var expensesForMonth)
                    ? expensesForMonth
                    : Enumerable.Empty<Expense>();
                summaries.Add(BuildMonthlySummary(year, month, monthlyExpenses, expenseTypes));
            }

            return summaries;
        }

        private static MonthlyExpenseSummary BuildMonthlySummary(
            int year,
            int month,
            IEnumerable<Expense> monthlyExpenses,
            IReadOnlyDictionary<int, ExpenseType> expenseTypes)
        {
            var expenses = monthlyExpenses.ToList();
            var totalAmount = expenses.Sum(expense => expense.Amount);
            var categories = expenses
                .GroupBy(expense => expense.ExpenseTypeId)
                .Select(group =>
                {
                    var expenseType = expenseTypes.TryGetValue(group.Key, out var matchingType)
                        ? matchingType
                        : null;
                    var amount = group.Sum(expense => expense.Amount);

                    return new ExpenseCategorySummary
                    {
                        ExpenseTypeId = group.Key,
                        ExpenseTypeCode = expenseType?.Code ?? "UNK",
                        ExpenseTypeName = expenseType?.Name ?? "Unknown",
                        Amount = amount,
                        Count = group.Count(),
                        Percentage = totalAmount > 0 ? Math.Round(amount / totalAmount * 100, 2) : 0
                    };
                })
                .OrderByDescending(category => category.Amount)
                .ToList();

            return new MonthlyExpenseSummary
            {
                Year = year,
                Month = month,
                TotalAmount = totalAmount,
                TransactionCount = expenses.Count,
                Categories = categories
            };
        }

        public async Task<IReadOnlyList<ExpenseCategorySummary>> GetCategoryBreakdownAsync(int year, int month, CancellationToken cancellationToken = default)
        {
            EnsureCanReadSummary();
            var summary = await GetMonthlySummaryAsync(year, month, cancellationToken).ConfigureAwait(false);
            return summary.Categories;
        }

        public async Task<decimal> GetTotalExpensesAsync(DateTime startDate, DateTime endDate, CancellationToken cancellationToken = default)
        {
            EnsureCanReadSummary();
            var allExpenses = await _expenseRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return allExpenses
                .Where(e => e.ExpenseDate >= startDate && e.ExpenseDate <= endDate && e.Status == "Active")
                .Sum(e => e.Amount);
        }

        private void EnsureCanReadSummary()
        {
            var roles = _userSession.Roles;
            var hasAuthorizedRole = roles?.Any(role =>
                role is not null
                && role.IsActive
                && !role.IsDeleted
                && (string.Equals(role.Code, "Admin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(role.Code, "Manager", StringComparison.OrdinalIgnoreCase))) == true;

            if (!_userSession.IsAuthenticated || _userSession.CurrentUser is null || !hasAuthorizedRole)
            {
                throw new UnauthorizedAccessException("Only authenticated Admin or Manager users can view expense summaries.");
            }
        }
    }
}
