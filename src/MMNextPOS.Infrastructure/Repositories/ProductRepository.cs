using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class ProductRepository : GenericRepository<Product>, IProductRepository
    {
        private const int DefaultMinStockAlertLevel = 5;

        public ProductRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Products")
        {
        }

        protected override bool ShouldUpdateProperty(PropertyInfo property)
        {
            // StockQuantity is a ledger balance; catalog edits must not overwrite it.
            return property.Name != nameof(Product.StockQuantity)
                && base.ShouldUpdateProperty(property);
        }

        public async Task<bool> ExistsBySkuAsync(string sku, int? excludedProductId = null, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(sku);

            const string sql = @"
SELECT EXISTS (
    SELECT 1
    FROM Products
    WHERE Sku = @Sku
      AND IsDeleted = 0
      AND (@ExcludedProductId IS NULL OR Id <> @ExcludedProductId)
)";

            return await Connection.ExecuteScalarAsync<bool>(
                new CommandDefinition(
                    sql,
                    new { Sku = sku, ExcludedProductId = excludedProductId },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<Product>> GetLowStockProductsAsync(CancellationToken cancellationToken = default, int? minStockAlertLevel = null, int? maxRecords = null)
        {
            if (maxRecords.HasValue && maxRecords.Value < 0)
            {
                maxRecords = 0;
            }

            var sql = @"
SELECT *
FROM Products
WHERE IsDeleted = 0
  AND IsActive = 1
  AND StockQuantity <= COALESCE(@MinStockAlertLevel, MinStockAlertLevel, @DefaultMinStockAlertLevel)
ORDER BY StockQuantity ASC, Name ASC";

            if (maxRecords.HasValue)
            {
                sql += "\nLIMIT @MaxRecords";
            }

            var result = await Connection.QueryAsync<Product>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        MinStockAlertLevel = minStockAlertLevel,
                        DefaultMinStockAlertLevel,
                        MaxRecords = maxRecords
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task AdjustStockAsync(int productId, int quantityAdjustment, string reason, int adjustedBy, CancellationToken cancellationToken = default)
        {
            const string updateSql = @"
UPDATE Products
SET StockQuantity = StockQuantity + @QuantityAdjustment,
    LastAdjustment = @LastAdjustment,
    AdjustedBy = @AdjustedBy,
    AdjustmentReason = @AdjustmentReason,
    IsActive = 1
WHERE Id = @ProductId
  AND IsDeleted = 0
  AND StockQuantity + @QuantityAdjustment >= 0";

            var rows = await Connection.ExecuteAsync(new CommandDefinition(
                updateSql,
                new
                {
                    QuantityAdjustment = quantityAdjustment,
                    LastAdjustment = DateTime.UtcNow,
                    AdjustedBy = adjustedBy,
                    AdjustmentReason = reason ?? "Stock adjustment",
                    ProductId = productId
                },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (rows == 1)
                return;

            const string currentStockSql = @"
SELECT StockQuantity
FROM Products
WHERE Id = @ProductId AND IsDeleted = 0
FOR UPDATE";
            var currentStock = await Connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(
                currentStockSql,
                new { ProductId = productId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (!currentStock.HasValue)
                throw new KeyNotFoundException($"Product {productId} not found");

            if ((long)currentStock.Value + quantityAdjustment < 0)
                throw new InvalidOperationException("Stock cannot go below zero");

            if (quantityAdjustment == 0)
                return;

            throw new InvalidOperationException($"Stock adjustment for product {productId} was not applied.");
        }

        public async Task<bool> TryDecrementStockAsync(int productId, int quantity, int adjustedBy, string reason, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "Quantity must be positive for a decrement.");
            }

            // Single atomic UPDATE: only active, non-deleted products with sufficient
            // stock can be sold; a sale must never reactivate a product.
            const string sql = @"
UPDATE Products
SET StockQuantity = StockQuantity - @Quantity,
    LastAdjustment = @LastAdjustment,
    AdjustedBy = @AdjustedBy,
    AdjustmentReason = @AdjustmentReason
WHERE Id = @ProductId AND IsActive = 1 AND IsDeleted = 0 AND StockQuantity >= @Quantity";

            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(sql,
                    new
                    {
                        Quantity = quantity,
                        LastAdjustment = DateTime.UtcNow,
                        AdjustedBy = adjustedBy,
                        AdjustmentReason = reason ?? "Stock adjustment",
                        ProductId = productId
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows == 1;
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
    AdjustmentReason = @AdjustmentReason,
    IsActive = 1
WHERE Id = @ProductId";

            var rows = await Connection.ExecuteAsync(
                new CommandDefinition(sql,
                    new
                    {
                        Quantity = quantity,
                        LastAdjustment = DateTime.UtcNow,
                        AdjustedBy = adjustedBy,
                        AdjustmentReason = reason ?? "Stock adjustment",
                        ProductId = productId
                    },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return rows == 1;
        }
    }
}
