using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class CustomerOutstandingRepository : GenericRepository<CustomerOutstanding>, ICustomerOutstandingRepository
    {
        public CustomerOutstandingRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "CustomerOutstandings")
        {
        }

        public async Task<IReadOnlyList<CustomerOutstanding>> GetByCustomerIdAsync(int customerId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM CustomerOutstandings
WHERE CustomerId = @CustomerId
  AND IsDeleted = 0
ORDER BY TransactionDate, Id";
            var rows = await Connection.QueryAsync<CustomerOutstanding>(new CommandDefinition(
                sql,
                new { CustomerId = customerId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }

        public async Task<IReadOnlyList<CustomerOutstanding>> GetBySaleIdAsync(int customerId, int saleId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM CustomerOutstandings
WHERE CustomerId = @CustomerId
  AND SaleId = @SaleId
  AND IsDeleted = 0
ORDER BY TransactionDate, Id";
            var rows = await Connection.QueryAsync<CustomerOutstanding>(new CommandDefinition(
                sql,
                new { CustomerId = customerId, SaleId = saleId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }

        public async Task<bool> TryApplyPaymentAsync(int outstandingId, decimal amount, CancellationToken cancellationToken = default)
        {
            const string sql = @"UPDATE CustomerOutstandings
SET CreditAmount = CreditAmount + @Amount,
    Status = CASE WHEN Balance <= @Amount THEN 'Cleared' ELSE Status END,
    Description = CONCAT(COALESCE(Description, ''),
        CASE WHEN COALESCE(Description, '') = '' THEN '' ELSE ' | ' END,
        'Payment applied: ', CAST(@Amount AS CHAR)),
    Balance = Balance - @Amount
WHERE Id = @OutstandingId
  AND IsDeleted = 0
  AND Status = 'Open'
  AND Balance >= @Amount
  AND @Amount > 0";
            var affected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { OutstandingId = outstandingId, Amount = amount },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return affected == 1;
        }
    }
}
