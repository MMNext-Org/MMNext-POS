using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PurchaseReturnDetailRepository : GenericRepository<PurchaseReturnDetail>, IPurchaseReturnDetailRepository
    {
        public PurchaseReturnDetailRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "PurchaseReturnDetails")
        {
        }

        public async Task<IReadOnlyList<PurchaseReturnDetail>> GetByPurchaseReturnIdForUpdateAsync(
            int returnId,
            CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("A purchase-return-detail locking read requires an active transaction.");
            }

            const string sql = @"SELECT Id, PurchaseReturnId, PurchaseDetailId, ProductId, Quantity,
    ReceivedQuantity, UnitPrice, LineTotal, Notes, CreatedAt, UpdatedAt,
    CreatedBy, UpdatedBy, IsDeleted
FROM PurchaseReturnDetails
WHERE PurchaseReturnId = @ReturnId AND IsDeleted = 0
ORDER BY Id
FOR UPDATE";

            var rows = await Connection.QueryAsync<PurchaseReturnDetail>(new CommandDefinition(
                sql,
                new { ReturnId = returnId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.AsList();
        }
    }
}
