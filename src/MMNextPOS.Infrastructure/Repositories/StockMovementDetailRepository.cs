using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class StockMovementDetailRepository : GenericRepository<StockMovementDetail>, IStockMovementDetailRepository
    {
        public StockMovementDetailRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "StockMovementDetails")
        {
        }

        public async Task<StockMovementDetail?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new InvalidOperationException("A stock movement detail row can only be locked inside an active transaction.");

            const string sql = @"SELECT *
FROM StockMovementDetails
WHERE Id = @Id AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<StockMovementDetail>(new CommandDefinition(
                sql,
                new { Id = id },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
