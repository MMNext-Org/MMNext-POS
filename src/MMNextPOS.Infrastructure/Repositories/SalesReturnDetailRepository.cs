using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SalesReturnDetailRepository : GenericRepository<SalesReturnDetail>, ISalesReturnDetailRepository
    {
        public SalesReturnDetailRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "SalesReturnDetails")
        {
        }

        /// <inheritdoc />
        public async Task<IReadOnlyList<SalesReturnDetail>> GetBySaleDetailIdAsync(int saleDetailId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT d.* FROM SalesReturnDetails d
INNER JOIN SalesReturns r ON r.Id = d.SalesReturnId
WHERE d.SaleDetailId = @SaleDetailId AND d.IsDeleted = 0 AND r.IsDeleted = 0
  AND r.Status IN ('Active', 'Completed')";
            var result = await Connection.QueryAsync<SalesReturnDetail>(new CommandDefinition(
                sql, new { SaleDetailId = saleDetailId }, transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<IReadOnlyList<SalesReturnDetail>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT d.* FROM SalesReturnDetails d
INNER JOIN SalesReturns r ON r.Id = d.SalesReturnId
WHERE r.SaleId = @SaleId AND d.IsDeleted = 0 AND r.IsDeleted = 0
  AND r.Status IN ('Active', 'Completed')
ORDER BY d.Id";
            var result = await Connection.QueryAsync<SalesReturnDetail>(new CommandDefinition(
                sql, new { SaleId = saleId }, transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<IReadOnlyList<SalesReturnDetail>> GetByReturnDateRangeAsync(
            System.DateTime fromDate,
            System.DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT d.Id, d.SalesReturnId, d.SaleDetailId, sd.ProductId, d.Quantity,
                                        d.UnitPrice, d.Reason,
                                        p.Id, p.Sku, p.Name
                                 FROM SalesReturnDetails d
                                 INNER JOIN SalesReturns r ON r.Id = d.SalesReturnId
                                 INNER JOIN SaleDetails sd ON sd.Id = d.SaleDetailId
                                 LEFT JOIN Products p ON p.Id = sd.ProductId
                                 WHERE d.IsDeleted = 0
                                   AND r.IsDeleted = 0
                                   AND r.Status = 'Completed'
                                   AND r.ReturnDate >= @FromDate
                                   AND r.ReturnDate <= @ToDate
                                 ORDER BY p.Name, sd.ProductId, d.Id";
            var command = new CommandDefinition(
                sql,
                new { FromDate = fromDate, ToDate = toDate },
                transaction: Transaction,
                cancellationToken: cancellationToken);
            var result = await Connection.QueryAsync<SalesReturnDetail, Product, SalesReturnDetail>(
                command,
                (detail, product) =>
                {
                    detail.Product = product is { Id: > 0 } ? product : null;
                    return detail;
                },
                splitOn: "Id").ConfigureAwait(false);
            return result.AsList();
        }
    }
}
