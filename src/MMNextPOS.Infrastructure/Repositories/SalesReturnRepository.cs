using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SalesReturnRepository : GenericRepository<SalesReturn>, ISalesReturnRepository
    {
        public SalesReturnRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "SalesReturns")
        {
        }

        public async Task<IReadOnlyList<SalesReturn>> GetByDateRangeAsync(
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT * FROM SalesReturns
WHERE ReturnDate >= @FromDate AND ReturnDate <= @ToDate
  AND IsDeleted = 0
ORDER BY ReturnDate, Id";
            var rows = await Connection.QueryAsync<SalesReturn>(new CommandDefinition(
                sql,
                new { FromDate = fromDate, ToDate = toDate },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }

        public async Task<IReadOnlyList<SalesReturn>> GetCompletedBySaleDateRangeAsync(
            DateTime fromSaleDateInclusiveUtc,
            DateTime toSaleDateExclusiveUtc,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT salesReturn.*
FROM SalesReturns salesReturn
INNER JOIN Sales sale ON sale.Id = salesReturn.SaleId
WHERE sale.SaleDate >= @FromSaleDateInclusiveUtc
  AND sale.SaleDate < @ToSaleDateExclusiveUtc
  AND sale.IsDeleted = 0
  AND sale.Status IN ('Completed', 'PartiallyReturned', 'Returned')
  AND salesReturn.Status = 'Completed'
  AND salesReturn.IsDeleted = 0
ORDER BY salesReturn.SaleId, salesReturn.ReturnDate, salesReturn.Id";
            var rows = await Connection.QueryAsync<SalesReturn>(new CommandDefinition(
                sql,
                new { FromSaleDateInclusiveUtc = fromSaleDateInclusiveUtc, ToSaleDateExclusiveUtc = toSaleDateExclusiveUtc },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }

        public async Task<IReadOnlyList<SalesReturn>> GetBySaleIdAsync(
            int saleId,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT * FROM SalesReturns
WHERE SaleId = @SaleId AND IsDeleted = 0
ORDER BY ReturnDate, Id";
            var rows = await Connection.QueryAsync<SalesReturn>(new CommandDefinition(
                sql,
                new { SaleId = saleId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }

        public Task<SalesReturn?> GetByRequestKeyAsync(
            string requestKey,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT * FROM SalesReturns
WHERE RequestKey = @RequestKey AND IsDeleted = 0
LIMIT 1";
            return Connection.QuerySingleOrDefaultAsync<SalesReturn>(new CommandDefinition(
                sql,
                new { RequestKey = requestKey },
                transaction: Transaction,
                cancellationToken: cancellationToken));
        }
    }
}
