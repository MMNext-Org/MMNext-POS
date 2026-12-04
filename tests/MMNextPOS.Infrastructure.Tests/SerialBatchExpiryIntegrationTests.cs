using System;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class SerialBatchExpiryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SerialBatchExpiryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task TryMarkExpiredBatchAsync_ClaimsActiveExpiredBatchOnlyOnce()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N")[..8];
            int productId;
            int batchId;
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                productId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Expired Batch Test Product', 10, 12, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"EXP-{suffix}" });

                batchId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO SerialBatches (BatchNumber, ProductId, ManufactureDate, ExpiryDate, Quantity,
    RemainingQuantity, CostPerUnit, IsActive, IsDeleted)
VALUES (@BatchNumber, @ProductId, @ManufactureDate, @ExpiryDate, 7, 7, 2.50, 1, 0);
SELECT LAST_INSERT_ID();", new
                {
                    BatchNumber = $"BATCH-{suffix}",
                    ProductId = productId,
                    ManufactureDate = DateTime.UtcNow.AddDays(-30),
                    ExpiryDate = DateTime.UtcNow.AddDays(-1)
                });
            }

            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var repository = scope.ServiceProvider.GetRequiredService<ISerialBatchRepository>();
                await unitOfWork.BeginTransactionAsync();
                var firstClaim = await repository.TryMarkExpiredBatchAsync(
                    batchId, productId, expectedRemainingQuantity: 7, DateTime.UtcNow);
                await unitOfWork.CommitAsync();

                await unitOfWork.BeginTransactionAsync();
                var secondClaim = await repository.TryMarkExpiredBatchAsync(
                    batchId, productId, expectedRemainingQuantity: 7, DateTime.UtcNow);
                await unitOfWork.CommitAsync();

                Assert.True(firstClaim);
                Assert.False(secondClaim);
            }

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                var storedBatch = await connection.QuerySingleAsync<SerialBatch>(
                    "SELECT * FROM SerialBatches WHERE Id = @BatchId", new { BatchId = batchId });
                Assert.False(storedBatch.IsActive);
                Assert.Equal(0, storedBatch.RemainingQuantity);
            }
        }
    }
}
