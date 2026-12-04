using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit.Sdk;

namespace MMNextPOS.Infrastructure.Tests;

[Collection(nameof(MySqlContainerCollection))]
public sealed class InventoryServiceStockMovementWriteIntegrationTests
{
    private const string AuditFailureTriggerName = "trg_test_fail_stock_movement_audit_insert";
    private readonly MySqlContainerFixture _fixture;

    public InventoryServiceStockMovementWriteIntegrationTests(MySqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AddStockMovementAsync_AuditFailure_RollsBackHeaderDetailsStockAndAudit()
    {
        if (_fixture.Container is null)
            throw SkipException.ForSkip("Stock movement write integration tests require a disposable Testcontainers MySQL database.");

        await InitializeDatabaseAsync();
        var productId = await CreateProductAsync();
        var movementNo = $"MOV-CREATE-{Guid.NewGuid():N}";
        var movement = new StockMovement
        {
            MovementNo = movementNo,
            MovementType = "Receive",
            MovementDate = DateTime.UtcNow,
            ProductId = productId,
            Quantity = 7,
            Reason = "Create rollback regression"
        };

        var triggerCreated = false;
        try
        {
            await CreateAuditFailureTriggerAsync();
            triggerCreated = true;

            using var scope = _fixture.ServiceProvider.CreateScope();
            var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
            var failure = await Assert.ThrowsAsync<MySqlException>(() => inventoryService.AddStockMovementAsync(
                movement,
                new[]
                {
                    new StockMovementDetail { ProductId = productId, Quantity = 3, UnitCost = 12.50m, LineTotal = 37.50m },
                    new StockMovementDetail { ProductId = productId, Quantity = 4, UnitCost = 12.50m, LineTotal = 50m }
                },
                CancellationToken.None));
            Assert.Contains("Forced stock movement audit failure", failure.Message);
        }
        finally
        {
            if (triggerCreated)
                await DropAuditFailureTriggerAsync();
        }

        Assert.True(movement.Id > 0, "The header insert should have occurred before the audit failure.");
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM StockMovements WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = movement.Id }));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM StockMovementDetails WHERE StockMovementId = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = movement.Id }));
        Assert.Equal(20, await GetProductStockAsync(productId));
        Assert.Equal(0, await GetAuditCountAsync(movement.Id, "Create", nameof(StockMovement)));
    }

    [Fact]
    public async Task AddStockMovementDetailAsync_AuditFailure_RollsBackDetailAndStock()
    {
        if (_fixture.Container is null)
            throw SkipException.ForSkip("Stock movement write integration tests require a disposable Testcontainers MySQL database.");

        await InitializeDatabaseAsync();
        var productId = await CreateProductAsync();
        var movement = await CreateMovementAsync(productId, Array.Empty<StockMovementDetail>());
        var attemptedDetail = new StockMovementDetail
        {
            StockMovementId = movement.Id,
            ProductId = productId,
            Quantity = 5,
            UnitCost = 12.50m,
            LineTotal = 62.50m
        };

        var triggerCreated = false;
        try
        {
            await CreateAuditFailureTriggerAsync();
            triggerCreated = true;

            using var scope = _fixture.ServiceProvider.CreateScope();
            var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
            var failure = await Assert.ThrowsAsync<MySqlException>(() => inventoryService.AddStockMovementDetailAsync(
                attemptedDetail,
                CancellationToken.None));
            Assert.Contains("Forced stock movement audit failure", failure.Message);
        }
        finally
        {
            if (triggerCreated)
                await DropAuditFailureTriggerAsync();
        }

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM StockMovements WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = movement.Id }));
        Assert.Equal(0, await GetActiveDetailCountAsync(movement.Id));
        Assert.Equal(20, await GetProductStockAsync(productId));
        Assert.True(attemptedDetail.Id > 0, "The detail insert should have occurred before the audit failure.");
        Assert.Equal(0, await GetAuditCountAsync(attemptedDetail.Id, "Create", nameof(StockMovementDetail)));
    }

    [Fact]
    public async Task UpdateStockMovementDetailAsync_AuditFailure_RollsBackDetailAndStock()
    {
        if (_fixture.Container is null)
            throw SkipException.ForSkip("Stock movement write integration tests require a disposable Testcontainers MySQL database.");

        await InitializeDatabaseAsync();
        var productId = await CreateProductAsync();
        var initialDetail = new StockMovementDetail { ProductId = productId, Quantity = 5, UnitCost = 12.50m, LineTotal = 62.50m };
        var movement = await CreateMovementAsync(productId, new[] { initialDetail });

        var triggerCreated = false;
        try
        {
            await CreateAuditFailureTriggerAsync();
            triggerCreated = true;

            using var scope = _fixture.ServiceProvider.CreateScope();
            var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
            var failure = await Assert.ThrowsAsync<MySqlException>(() => inventoryService.UpdateStockMovementDetailAsync(
                new StockMovementDetail
                {
                    Id = initialDetail.Id,
                    StockMovementId = movement.Id,
                    ProductId = productId,
                    Quantity = 9,
                    UnitCost = 12.50m,
                    LineTotal = 112.50m
                },
                CancellationToken.None));
            Assert.Contains("Forced stock movement audit failure", failure.Message);
        }
        finally
        {
            if (triggerCreated)
                await DropAuditFailureTriggerAsync();
        }

        Assert.Equal(5, await GetDetailQuantityAsync(initialDetail.Id));
        Assert.Equal(25, await GetProductStockAsync(productId));
        Assert.Equal(0, await GetAuditCountAsync(initialDetail.Id, "Update", nameof(StockMovementDetail)));
    }

    [Fact]
    public async Task DeleteStockMovementDetailAsync_AuditFailure_RollsBackDetailAndStock()
    {
        if (_fixture.Container is null)
            throw SkipException.ForSkip("Stock movement write integration tests require a disposable Testcontainers MySQL database.");

        await InitializeDatabaseAsync();
        var productId = await CreateProductAsync();
        var initialDetail = new StockMovementDetail { ProductId = productId, Quantity = 5, UnitCost = 12.50m, LineTotal = 62.50m };
        var movement = await CreateMovementAsync(productId, new[] { initialDetail });

        var triggerCreated = false;
        try
        {
            await CreateAuditFailureTriggerAsync();
            triggerCreated = true;

            using var scope = _fixture.ServiceProvider.CreateScope();
            var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
            var failure = await Assert.ThrowsAsync<MySqlException>(() => inventoryService.DeleteStockMovementDetailAsync(
                initialDetail.Id,
                CancellationToken.None));
            Assert.Contains("Forced stock movement audit failure", failure.Message);
        }
        finally
        {
            if (triggerCreated)
                await DropAuditFailureTriggerAsync();
        }

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM StockMovementDetails WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = initialDetail.Id }));
        Assert.Equal(5, await GetDetailQuantityAsync(initialDetail.Id));
        Assert.Equal(25, await GetProductStockAsync(productId));
        Assert.Equal(0, await GetAuditCountAsync(initialDetail.Id, "Delete", nameof(StockMovementDetail)));
    }

    private async Task InitializeDatabaseAsync()
    {
        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
    }

    private async Task<int> CreateProductAsync()
    {
        var productId = await ScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Stock movement write regression product', 12.50, 20, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"MOVWRITE-{Guid.NewGuid():N}" });
        return checked((int)productId);
    }

    private async Task<StockMovement> CreateMovementAsync(int productId, IReadOnlyList<StockMovementDetail> details)
    {
        using var scope = _fixture.ServiceProvider.CreateScope();
        var inventoryService = scope.ServiceProvider.GetRequiredService<IInventoryService>();
        return await inventoryService.AddStockMovementAsync(
            new StockMovement
            {
                MovementNo = $"MOV-SEED-{Guid.NewGuid():N}",
                MovementType = "Receive",
                MovementDate = DateTime.UtcNow,
                ProductId = productId,
                Quantity = details.Sum(detail => detail.Quantity),
                Reason = "Seed movement for rollback regression"
            },
            details,
            CancellationToken.None);
    }

    private async Task CreateAuditFailureTriggerAsync()
    {
        await ExecuteAsync($@"
CREATE TRIGGER `{AuditFailureTriggerName}`
BEFORE INSERT ON ChangeDateLogs
FOR EACH ROW
SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'Forced stock movement audit failure';");
    }

    private async Task DropAuditFailureTriggerAsync()
    {
        await ExecuteAsync($"DROP TRIGGER IF EXISTS `{AuditFailureTriggerName}`");
    }

    private Task<int> GetProductStockAsync(int productId) =>
        ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id AND IsDeleted = 0 LIMIT 1", new { Id = productId });

    private Task<int> GetActiveDetailCountAsync(int movementId) =>
        ScalarAsync<int>("SELECT COUNT(*) FROM StockMovementDetails WHERE StockMovementId = @Id AND IsDeleted = 0 LIMIT 1", new { Id = movementId });

    private Task<int> GetDetailQuantityAsync(int detailId) =>
        ScalarAsync<int>("SELECT Quantity FROM StockMovementDetails WHERE Id = @Id AND IsDeleted = 0 LIMIT 1", new { Id = detailId });

    private Task<int> GetAuditCountAsync(int entityId, string action, string entityName) =>
        ScalarAsync<int>(@"
SELECT COUNT(*)
FROM ChangeDateLogs
WHERE EntityName = @EntityName AND EntityId = @EntityId AND Action = @Action
LIMIT 1", new { EntityName = entityName, EntityId = entityId, Action = action });

    private async Task<T> ScalarAsync<T>(string sql, object? parameters = null)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        var value = await connection.ExecuteScalarAsync<T>(sql, parameters);
        return value is null
            ? throw new InvalidOperationException("Expected scalar query result, but the database returned NULL.")
            : value;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await connection.ExecuteAsync(sql);
    }
}
