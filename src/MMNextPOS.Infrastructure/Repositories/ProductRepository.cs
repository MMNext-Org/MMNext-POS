using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class ProductRepository : GenericRepository<Product>, IProductRepository
    {
        public ProductRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Products")
        {
        }

        public async Task<IReadOnlyList<Product>> GetLowStockProductsAsync(CancellationToken cancellationToken = default, int? minStockAlertLevel = null)
        {
            var level = minStockAlertLevel ?? 5;  // Default value if not provided
            const string sql = "SELECT * FROM Products WHERE IsDeleted = 0 AND IsActive = 1 AND TenantId = @TenantId AND StockQuantity <= @MinStockAlertLevel";
            var result = await Connection.QueryAsync<Product>(sql, new { MinStockAlertLevel = level, TenantId = TenantContext.CurrentTenantIdValue }, Transaction).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task AdjustStockAsync(int productId, int quantityAdjustment, string reason, int adjustedBy, CancellationToken cancellationToken = default)
        {
            // Single atomic UPDATE with a negative-stock guard in the
            // WHERE clause. The previous read-modify-write raced with
            // concurrent sales/issues and could lose updates or drive
            // stock negative between the check and the write.
            const string sql = @"
                UPDATE Products
                SET StockQuantity = StockQuantity + @Adjustment,
                    LastAdjustment = @LastAdjustment,
                    AdjustedBy = @AdjustedBy,
                    AdjustmentReason = @AdjustmentReason
                WHERE Id = @ProductId AND TenantId = @TenantId
                  AND StockQuantity + @Adjustment >= 0";

            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(sql,
                    new
                    {
                        Adjustment = quantityAdjustment,
                        LastAdjustment = DateTime.UtcNow,
                        AdjustedBy = adjustedBy,
                        AdjustmentReason = reason ?? "Stock adjustment",
                        ProductId = productId,
                        TenantId = TenantContext.CurrentTenantIdValue
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (rows != 1)
            {
                var product = await GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
                if (product == null)
                    throw new KeyNotFoundException($"Product {productId} not found");
                throw new InvalidOperationException(
                    $"Stock cannot go below zero for product {product.Name} " +
                    $"(available {product.StockQuantity}, adjustment {quantityAdjustment})");
            }
        }

        public async Task<bool> TryDecrementStockAsync(int productId, int quantity, int adjustedBy, string reason, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity must be positive for a decrement.");
            }

            // Single atomic UPDATE: only succeeds when Id matches AND stock is sufficient.
            // Returns rows-affected so the caller can tell "no such product" from
            // "insufficient stock" by checking the row's existence separately if needed.
            const string sql = @"
UPDATE Products
SET StockQuantity = StockQuantity - @Quantity,
    LastAdjustment = @LastAdjustment,
    AdjustedBy = @AdjustedBy,
    AdjustmentReason = @AdjustmentReason
WHERE Id = @ProductId AND TenantId = @TenantId AND StockQuantity >= @Quantity";

            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(sql,
                    new
                    {
                        Quantity = quantity,
                        LastAdjustment = DateTime.UtcNow,
                        AdjustedBy = adjustedBy,
                        AdjustmentReason = reason ?? "Stock adjustment",
                        ProductId = productId,
                        TenantId = TenantContext.CurrentTenantIdValue
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows == 1;
        }

        public async Task<IReadOnlyList<Product>> SearchAsync(string keyword, int skip, int take, string searchMethod = "Contains", CancellationToken cancellationToken = default)
        {
            // "Contains" -> %keyword% ; "StartsWith" -> keyword%
            var useStartsWith = string.Equals(searchMethod, "StartsWith", StringComparison.OrdinalIgnoreCase);
            var kw = useStartsWith ? $"{keyword}%" : $"%{keyword}%";
            const string sql = @"
SELECT * FROM Products
WHERE IsDeleted = 0
  AND IsActive = 1
  AND TenantId = @TenantId
  AND (Sku LIKE @kw OR Name LIKE @kw OR Barcode LIKE @kw)
ORDER BY Sku
LIMIT @skip, @take";

            var result = await Connection.QueryAsync<Product>(
                new CommandDefinition(sql, new { kw, skip, take, TenantId = TenantContext.CurrentTenantIdValue }, transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return null;

            const string sql = @"
SELECT * FROM Products
WHERE IsDeleted = 0
  AND IsActive = 1
  AND TenantId = @TenantId
  AND Barcode = @barcode
LIMIT 1";

            return await Connection.QuerySingleOrDefaultAsync<Product>(
                new CommandDefinition(sql, new { barcode, TenantId = TenantContext.CurrentTenantIdValue }, transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<bool> TryIncrementStockAsync(int productId, int quantity, int adjustedBy, string reason, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity must be positive for an increment.");
            }

            // Single atomic UPDATE: only succeeds when Id matches. There is no
            // stock-sufficiency check (incrementing is always possible).
            const string sql = @"
UPDATE Products
SET StockQuantity = StockQuantity + @Quantity,
    LastAdjustment = @LastAdjustment,
    AdjustedBy = @AdjustedBy,
    AdjustmentReason = @AdjustmentReason
WHERE Id = @ProductId AND TenantId = @TenantId";

            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(sql,
                    new
                    {
                        Quantity = quantity,
                        LastAdjustment = DateTime.UtcNow,
                        AdjustedBy = adjustedBy,
                        AdjustmentReason = reason ?? "Stock adjustment",
                        ProductId = productId,
                        TenantId = TenantContext.CurrentTenantIdValue
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows == 1;
        }
    }
}
