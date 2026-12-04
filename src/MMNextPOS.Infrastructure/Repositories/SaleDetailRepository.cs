using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SaleDetailRepository : GenericRepository<SaleDetail>, ISaleDetailRepository
    {
        public SaleDetailRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "SaleDetails")
        {
        }

        public async Task<SaleDetail?> GetByIdForSaleForUpdateAsync(int saleId, int saleDetailId, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new InvalidOperationException("A sale detail row can only be locked inside an active transaction.");

            const string sql = @"SELECT *
FROM SaleDetails
WHERE Id = @SaleDetailId
  AND SaleId = @SaleId
  AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<SaleDetail>(new CommandDefinition(
                sql,
                new { SaleId = saleId, SaleDetailId = saleDetailId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SaleDetail>> GetBySaleDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT sd.Id, sd.SaleId, sd.ProductId, sd.Quantity, sd.UnitPrice, sd.DiscountAmount,
                                        sd.TaxAmount, sd.LineTotal, sd.DiscountPercentage,
                                        p.Id, p.Sku, p.Name
                                 FROM SaleDetails sd
                                 INNER JOIN Sales s ON s.Id = sd.SaleId AND s.IsDeleted = 0
                                 LEFT JOIN Products p ON p.Id = sd.ProductId
                                 WHERE sd.IsDeleted = 0
                                   AND s.SaleDate >= @FromDate
                                   AND s.SaleDate <= @ToDate
                                   AND s.Status IN ('Completed', 'PartiallyReturned', 'Returned')
                                 ORDER BY p.Name, sd.ProductId, sd.Id";
            var command = new CommandDefinition(
                sql,
                new { FromDate = fromDate, ToDate = toDate },
                transaction: Transaction,
                cancellationToken: cancellationToken);
            var result = await Connection.QueryAsync<SaleDetail, Product, SaleDetail>(
                command,
                (detail, product) =>
                {
                    detail.Product = product is { Id: > 0 } ? product : null;
                    return detail;
                },
                splitOn: "Id").ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<IReadOnlyList<SaleDetail>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM SaleDetails WHERE SaleId = @SaleId AND IsDeleted = 0";
            var result = await Connection.QueryAsync<SaleDetail>(sql, new { SaleId = saleId }, Transaction).ConfigureAwait(false);
            return result.AsList();
        }
    }
}
