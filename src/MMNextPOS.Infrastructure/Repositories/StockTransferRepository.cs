using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class StockTransferRepository : GenericRepository<StockTransfer>, IStockTransferRepository
    {
        public StockTransferRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "StockTransfers")
        {
        }

        public async Task<StockTransfer?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new InvalidOperationException("A stock transfer row can only be locked inside an active transaction.");

            const string sql = @"SELECT *
FROM StockTransfers
WHERE Id = @Id AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<StockTransfer>(new CommandDefinition(
                sql,
                new { Id = id },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
