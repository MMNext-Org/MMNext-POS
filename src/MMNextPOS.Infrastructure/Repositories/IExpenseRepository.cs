using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IExpenseRepository : IRepository<Expense>
    {
        Task<bool> ExpenseNoExistsAsync(string expenseNo, CancellationToken cancellationToken = default);
        /// <summary>Returns null only when the ExpenseNo unique key is already occupied.</summary>
        Task<Expense?> TryAddWithUniqueExpenseNoAsync(Expense expense, CancellationToken cancellationToken = default);
    }
}
