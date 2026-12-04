using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PurchaseReturnRepository : GenericRepository<PurchaseReturn>, IPurchaseReturnRepository
    {
        public PurchaseReturnRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "PurchaseReturns")
        {
        }

        public async Task<PurchaseReturn?> GetByIdForUpdateAsync(int returnId, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("A purchase-return locking read requires an active transaction.");
            }

            const string sql = @"SELECT * FROM PurchaseReturns
WHERE Id = @ReturnId AND IsDeleted = 0
FOR UPDATE";

            return await Connection.QuerySingleOrDefaultAsync<PurchaseReturn>(new CommandDefinition(
                sql,
                new { ReturnId = returnId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
