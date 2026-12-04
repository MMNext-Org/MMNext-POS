using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class ExpenseRepository : GenericRepository<Expense>, IExpenseRepository
    {
        public ExpenseRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Expenses")
        {
        }

        public Task<bool> ExpenseNoExistsAsync(string expenseNo, CancellationToken cancellationToken = default)
        {
            const string sql = "SELECT EXISTS (SELECT 1 FROM Expenses WHERE ExpenseNo = @ExpenseNo)";
            return Connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(sql, new { ExpenseNo = expenseNo }, transaction: Transaction, cancellationToken: cancellationToken));
        }

        public async Task<Expense?> TryAddWithUniqueExpenseNoAsync(Expense expense, CancellationToken cancellationToken = default)
        {
            try
            {
                return await AddAsync(expense, cancellationToken).ConfigureAwait(false);
            }
            catch (MySqlException exception) when (IsExpenseNoDuplicate(exception))
            {
                return null;
            }
        }

        private static bool IsExpenseNoDuplicate(MySqlException exception)
        {
            // The recurring-occurrence unique key must propagate rather than be treated as a number collision.
            if (exception.Number != 1062)
                return false;

            const string keyMarker = "for key";
            var keyMarkerIndex = exception.Message.LastIndexOf(keyMarker, StringComparison.OrdinalIgnoreCase);
            if (keyMarkerIndex < 0)
                return false;

            var violatedKey = exception.Message[(keyMarkerIndex + keyMarker.Length)..];
            return violatedKey.Contains("ExpenseNo", StringComparison.OrdinalIgnoreCase);
        }
    }
}
