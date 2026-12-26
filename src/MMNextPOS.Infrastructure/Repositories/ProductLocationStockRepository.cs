using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    /// <summary>
    /// Per-location stock balances (ProductLocationStocks), tenant-scoped.
    /// Adjustments are single atomic UPDATEs with a negative-stock guard,
    /// mirroring ProductRepository.TryDecrementStockAsync.
    /// </summary>
    public interface IProductLocationStockRepository
    {
        /// <summary>Balance at the location, or null when the product is not tracked there.</summary>
        Task<int?> GetQuantityAsync(int productId, int locationId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Atomically add <paramref name="delta"/> (may be negative) to the
        /// location balance, creating the row when missing. Returns false
        /// when the result would go below zero.
        /// </summary>
        Task<bool> TryAdjustAsync(int productId, int locationId, int delta, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ProductLocationStock>> GetByProductAsync(int productId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ProductLocationStock>> GetByLocationAsync(int locationId, CancellationToken cancellationToken = default);
    }

    public class ProductLocationStockRepository : GenericRepository<ProductLocationStock>, IProductLocationStockRepository
    {
        public ProductLocationStockRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "ProductLocationStocks")
        {
        }

        public async Task<int?> GetQuantityAsync(int productId, int locationId, CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT Quantity FROM ProductLocationStocks
WHERE TenantId = @TenantId AND ProductId = @ProductId AND LocationId = @LocationId AND IsDeleted = 0";
            return await Connection.QuerySingleOrDefaultAsync<int?>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, ProductId = productId, LocationId = locationId },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<bool> TryAdjustAsync(int productId, int locationId, int delta, CancellationToken cancellationToken = default)
        {
            if (delta == 0)
                return true;

            // Ensure the row exists, then one guarded atomic update.
            const string insertSql = @"
INSERT IGNORE INTO ProductLocationStocks (TenantId, ProductId, LocationId, Quantity, CreatedAt, IsDeleted)
VALUES (@TenantId, @ProductId, @LocationId, 0, UTC_TIMESTAMP(), 0)";
            await Connection.ExecuteAsync(
                new CommandDefinition(insertSql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, ProductId = productId, LocationId = locationId },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            const string updateSql = @"
UPDATE ProductLocationStocks
SET Quantity = Quantity + @Delta, UpdatedAt = UTC_TIMESTAMP()
WHERE TenantId = @TenantId AND ProductId = @ProductId AND LocationId = @LocationId
  AND IsDeleted = 0 AND Quantity + @Delta >= 0";
            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(updateSql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, ProductId = productId, LocationId = locationId, Delta = delta },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows == 1;
        }

        public async Task<IReadOnlyList<ProductLocationStock>> GetByProductAsync(int productId, CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT * FROM ProductLocationStocks
WHERE TenantId = @TenantId AND ProductId = @ProductId AND IsDeleted = 0
ORDER BY LocationId";
            var result = await Connection.QueryAsync<ProductLocationStock>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, ProductId = productId },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<IReadOnlyList<ProductLocationStock>> GetByLocationAsync(int locationId, CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT * FROM ProductLocationStocks
WHERE TenantId = @TenantId AND LocationId = @LocationId AND IsDeleted = 0
ORDER BY ProductId";
            var result = await Connection.QueryAsync<ProductLocationStock>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, LocationId = locationId },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }
    }
}
