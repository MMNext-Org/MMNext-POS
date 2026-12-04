using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Tests;

[Collection(nameof(MySqlContainerCollection))]
public sealed class InventoryServiceStockMovementUpdateIntegrationTests
{
    private const string FailureTriggerName = "trg_test_fail_stock_movement_detail_insert";
    private readonly MySqlContainerFixture _fixture;

    public InventoryServiceStockMovementUpdateIntegrationTests(MySqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpdateStockMovementAsync_ReplacementDetailInsertFails_RollsBackHeaderDetailsStockAndAudit()
    {
        // This test resets the schema and creates a trigger, so it must never run against
        // a caller-supplied or otherwise external MySQL connection.
        if (_fixture.Container is null)
            return;

        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

        var productId = (int)(await ScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Stock movement rollback test product', 12.50, 20, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"MOVUPD-{Guid.NewGuid():N}" }));

        StockMovement createdMovement;
        using (var createScope = _fixture.ServiceProvider.CreateScope())
        {
            var inventoryService = createScope.ServiceProvider.GetRequiredService<IInventoryService>();
            createdMovement = await inventoryService.AddStockMovementAsync(
                new StockMovement
                {
                    MovementNo = $"MOV-{Guid.NewGuid():N}",
                    MovementType = "Receive",
                    MovementDate = new DateTime(2026, 12, 1),
                    ProductId = productId,
                    Quantity = 10,
                    Reason = "Initial test receipt"
                },
                new[]
                {
                    new StockMovementDetail
                    {
                        ProductId = productId,
                        Quantity = 10,
                        UnitCost = 12.50m,
                        LineTotal = 125m,
                        SerialNumber = "SER-ROLLBACK-1",
                        BatchNumber = "BATCH-ROLLBACK-1",
                        ExpiryDate = new DateTime(2027, 12, 1),
                        LocationId = null,
                        ReferenceDetailId = 41,
                        Notes = "Original detail metadata"
                    }
                });
        }

        var originalDetailId = await ScalarAsync<int>(@"
SELECT Id
FROM StockMovementDetails
WHERE StockMovementId = @MovementId AND IsDeleted = 0
ORDER BY Id
LIMIT 1", new { MovementId = createdMovement.Id });
        Assert.Equal(30, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id LIMIT 1", new { Id = productId }));

        var triggerCreated = false;
        try
        {
            await ExecuteAsync($@"
CREATE TRIGGER `{FailureTriggerName}`
BEFORE INSERT ON StockMovementDetails
FOR EACH ROW
SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Forced replacement detail failure';");
            triggerCreated = true;

            using (var updateScope = _fixture.ServiceProvider.CreateScope())
            {
                var inventoryService = updateScope.ServiceProvider.GetRequiredService<IInventoryService>();
                var replacementMovement = new StockMovement
                {
                    Id = createdMovement.Id,
                    MovementNo = createdMovement.MovementNo,
                    MovementType = "Issue",
                    MovementDate = createdMovement.MovementDate,
                    ProductId = productId,
                    Quantity = 5,
                    Reason = "Replacement that must roll back",
                    IsActive = true
                };
                var failure = await Assert.ThrowsAsync<MySqlException>(() => inventoryService.UpdateStockMovementAsync(
                    replacementMovement,
                    new[]
                    {
                        new StockMovementDetail
                        {
                            ProductId = productId,
                            Quantity = 5,
                            UnitCost = 12.50m,
                            LineTotal = 62.50m,
                            SerialNumber = "SER-REPLACEMENT",
                            BatchNumber = "BATCH-REPLACEMENT"
                        }
                    },
                    CancellationToken.None));

                Assert.Contains("Forced replacement detail failure", failure.Message);
            }
        }
        finally
        {
            if (triggerCreated)
                await ExecuteAsync($"DROP TRIGGER IF EXISTS `{FailureTriggerName}`");
        }

        var persistedMovementType = await ScalarAsync<string>(
            "SELECT MovementType FROM StockMovements WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = createdMovement.Id });
        Assert.Equal("Receive", persistedMovementType);

        var activeDetails = await QueryAsync<StockMovementDetail>(@"
SELECT Id, StockMovementId, ProductId, Quantity, UnitCost, LineTotal, SerialNumber, BatchNumber,
       ExpiryDate, LocationId, ReferenceDetailId, Notes
FROM StockMovementDetails
WHERE StockMovementId = @MovementId AND IsDeleted = 0
ORDER BY Id
LIMIT 10", new { MovementId = createdMovement.Id });
        var persistedDetail = Assert.Single(activeDetails);
        Assert.Equal(originalDetailId, persistedDetail.Id);
        Assert.Equal(10, persistedDetail.Quantity);
        Assert.Equal(12.50m, persistedDetail.UnitCost);
        Assert.Equal(125m, persistedDetail.LineTotal);
        Assert.Equal("SER-ROLLBACK-1", persistedDetail.SerialNumber);
        Assert.Equal("BATCH-ROLLBACK-1", persistedDetail.BatchNumber);
        Assert.Equal(new DateTime(2027, 12, 1), persistedDetail.ExpiryDate);
        Assert.Equal(41, persistedDetail.ReferenceDetailId);
        Assert.Equal("Original detail metadata", persistedDetail.Notes);
        Assert.Equal(30, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id LIMIT 1", new { Id = productId }));
        Assert.Equal(0, await ScalarAsync<int>(@"
SELECT COUNT(*)
FROM ChangeDateLogs
WHERE EntityName = 'StockMovement' AND EntityId = @Id AND Action = 'Update'
LIMIT 1", new { Id = createdMovement.Id }));
    }

    [Fact]
    public async Task UpdateStockMovementAsync_ConcurrentEditsWaitOnMovementHeaderAndKeepStockConsistent()
    {
        // This test uses performance_schema lock inspection and must never access an external database.
        if (_fixture.Container is null)
            return;

        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

        var productId = checked((int)(await ScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Concurrent movement update product', 12.50, 20, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"MOVLOCK-{Guid.NewGuid():N}" })));

        StockMovement createdMovement;
        using (var createScope = _fixture.ServiceProvider.CreateScope())
        {
            var inventoryService = createScope.ServiceProvider.GetRequiredService<IInventoryService>();
            createdMovement = await inventoryService.AddStockMovementAsync(
                new StockMovement
                {
                    MovementNo = $"MOV-{Guid.NewGuid():N}",
                    MovementType = "Receive",
                    MovementDate = new DateTime(2026, 12, 1),
                    ProductId = productId,
                    Quantity = 10,
                    Reason = "Initial concurrent-edit receipt"
                },
                new[] { new StockMovementDetail { ProductId = productId, Quantity = 10, UnitCost = 12.50m, LineTotal = 125m } });
        }

        await using var blockerConnection = new MySqlConnection(_fixture.ConnectionString);
        await blockerConnection.OpenAsync();
        await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
        var lockedMovementId = await blockerConnection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT Id FROM StockMovements WHERE Id = @Id AND IsDeleted = 0 FOR UPDATE",
            new { Id = createdMovement.Id },
            transaction: blockerTransaction));
        Assert.Equal(createdMovement.Id, lockedMovementId);

        var firstUpdate = UpdateMovementAsync(createdMovement, productId, quantity: 6);
        var secondUpdate = UpdateMovementAsync(createdMovement, productId, quantity: 8);
        var observedBothLockWaiters = await WaitForMovementLockWaitersAsync(expectedWaiters: 2, TimeSpan.FromSeconds(10));

        await blockerTransaction.CommitAsync();
        await Task.WhenAll(firstUpdate, secondUpdate).WaitAsync(TimeSpan.FromSeconds(20));
        Assert.True(observedBothLockWaiters, "Both editors should wait for the movement row lock.");

        var finalQuantity = await ScalarAsync<int>(@"
SELECT Quantity
FROM StockMovementDetails
WHERE StockMovementId = @MovementId AND IsDeleted = 0
ORDER BY Id DESC
LIMIT 1", new { MovementId = createdMovement.Id });
        var finalStock = await ScalarAsync<int>(
            "SELECT StockQuantity FROM Products WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = productId });
        Assert.Equal(20 + finalQuantity, finalStock);
    }

    private async Task UpdateMovementAsync(StockMovement createdMovement, int productId, int quantity)
    {
        using var scope = _fixture.ServiceProvider.CreateScope();
        var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
        await inventoryService.UpdateStockMovementAsync(
            new StockMovement
            {
                Id = createdMovement.Id,
                MovementNo = createdMovement.MovementNo,
                MovementType = "Receive",
                MovementDate = createdMovement.MovementDate,
                ProductId = productId,
                Quantity = quantity,
                Reason = $"Concurrent replacement {quantity}",
                IsActive = true
            },
            new[] { new StockMovementDetail { ProductId = productId, Quantity = quantity, UnitCost = 12.50m, LineTotal = quantity * 12.50m } },
            CancellationToken.None);
    }

    private async Task<bool> WaitForMovementLockWaitersAsync(int expectedWaiters, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var waiters = await ScalarAsync<int>(@"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'StockMovements'
  AND LOCK_TYPE = 'RECORD'
  AND INDEX_NAME = 'PRIMARY'
  AND LOCK_STATUS = 'WAITING'
LIMIT 1", new { });
            if (waiters >= expectedWaiters)
                return true;

            await Task.Delay(25);
        }

        return false;
    }

    private async Task<T?> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<T?>(sql, parameters);
    }

    private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        var rows = await connection.QueryAsync<T>(sql, parameters);
        return rows.ToList();
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync(sql);
    }
}
