using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PurchaseDetailRepository : GenericRepository<PurchaseDetail>, IPurchaseDetailRepository
    {
        public PurchaseDetailRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "PurchaseDetails")
        {
        }

        public async Task<IReadOnlyList<PurchaseDetail>> GetByPurchaseIdAsync(
            int purchaseId,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM PurchaseDetails
WHERE PurchaseId = @PurchaseId
  AND IsDeleted = 0
ORDER BY Id";

            var rows = await Connection.QueryAsync<PurchaseDetail>(new CommandDefinition(
                sql,
                new { PurchaseId = purchaseId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.AsList();
        }

        public async Task<IReadOnlyList<PurchaseDetail>> GetByPurchaseIdForUpdateAsync(
            int purchaseId,
            CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("A purchase-detail locking read requires an active transaction.");
            }

            const string sql = @"SELECT * FROM PurchaseDetails
WHERE PurchaseId = @PurchaseId
  AND IsDeleted = 0
ORDER BY Id
FOR UPDATE";

            var rows = await Connection.QueryAsync<PurchaseDetail>(new CommandDefinition(
                sql,
                new { PurchaseId = purchaseId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows.AsList();
        }
    }
}
