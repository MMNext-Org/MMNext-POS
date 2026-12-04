using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class StockMovementRepository : GenericRepository<StockMovement>, IStockMovementRepository
    {
        public StockMovementRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "StockMovements")
        {
        }

        public async Task<StockMovement?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new InvalidOperationException("A stock movement row can only be locked inside an active transaction.");

            const string sql = @"SELECT *
FROM StockMovements
WHERE Id = @Id AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<StockMovement>(new CommandDefinition(
                sql,
                new { Id = id },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
