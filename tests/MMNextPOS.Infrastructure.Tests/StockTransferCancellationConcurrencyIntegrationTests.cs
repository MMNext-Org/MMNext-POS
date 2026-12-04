using System;
using System.Threading.Tasks;
using Dapper;
using Moq;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit.Sdk;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Infrastructure.Tests;

public sealed class StockTransferCancellationConcurrencyIntegrationTests
{
    private const string TestDatabaseUsername = "test";
    private const string TestDatabasePassword = "test";
    private const string TestRootPassword = "mmnextpos-transfer-concurrency-test-root-only";

    [DockerAvailableFact]
    public async Task TransferStateTransitions_ConcurrentCancelAndReceiveRestoreStockOnlyOnce()
    {
        await using var container = await StartDisposableContainerAsync();
        var connectionString = container.GetConnectionString();
        await GrantDataLockInspectionAsync(connectionString);
        await CreateMinimalSchemaAsync(connectionString);

        var doubleCancel = await SeedInTransitTransferAsync(connectionString, "DOUBLE-CANCEL");
        var cancelResults = await RunCompetingOperationsAsync(
            connectionString,
            doubleCancel.TransferId,
            () => TryCancelAsync(connectionString, doubleCancel.TransferId),
            () => TryCancelAsync(connectionString, doubleCancel.TransferId));

        Assert.Equal(1, CountSuccesses(cancelResults.First, cancelResults.Second));
        Assert.Equal("Cancelled", await ReadScalarAsync<string>(
            connectionString,
            "SELECT Status FROM StockTransfers WHERE Id = @TransferId LIMIT 1",
            new { doubleCancel.TransferId }));
        Assert.Equal(10, await ReadScalarAsync<int>(
            connectionString,
            "SELECT StockQuantity FROM Products WHERE Id = @ProductId LIMIT 1",
            new { doubleCancel.ProductId }));

        var cancelAndReceive = await SeedInTransitTransferAsync(connectionString, "CANCEL-RECEIVE");
        var mixedResults = await RunCompetingOperationsAsync(
            connectionString,
            cancelAndReceive.TransferId,
            () => TryCancelAsync(connectionString, cancelAndReceive.TransferId),
            () => TryReceiveAsync(connectionString, cancelAndReceive.TransferId, cancelAndReceive.DetailId));

        Assert.Equal(1, CountSuccesses(mixedResults.First, mixedResults.Second));
        var finalStatus = await ReadScalarAsync<string>(
            connectionString,
            "SELECT Status FROM StockTransfers WHERE Id = @TransferId LIMIT 1",
            new { cancelAndReceive.TransferId });
        var receivedQuantity = await ReadScalarAsync<int?>(
            connectionString,
            "SELECT ReceivedQuantity FROM StockTransferDetails WHERE Id = @DetailId LIMIT 1",
            new { cancelAndReceive.DetailId });
        var finalStock = await ReadScalarAsync<int>(
            connectionString,
            "SELECT StockQuantity FROM Products WHERE Id = @ProductId LIMIT 1",
            new { cancelAndReceive.ProductId });

        Assert.True(finalStatus is "Cancelled" or "Received");
        Assert.Equal(finalStatus == "Received" ? 10 : 0, receivedQuantity.GetValueOrDefault());
        Assert.Equal(10, finalStock);
    }

    private static async Task<MySqlContainer> StartDisposableContainerAsync()
    {
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MMNEXTPOS_CONNECTION_STRING")))
        {
            throw SkipException.ForSkip("This regression uses only its own disposable MySQL container; external database connections are prohibited.");
        }

        if (!DockerAvailabilityProbe.IsDaemonAvailable())
        {
            throw SkipException.ForSkip("Docker is unavailable; the disposable MySQL concurrency regression is skipped.");
        }

        var container = new MySqlBuilder()
            .WithDatabase("mmnextpos_transfer_concurrency_test")
            .WithUsername(TestDatabaseUsername)
            .WithPassword(TestDatabasePassword)
            .WithImage("mysql:8.0")
            .WithCommand("--log-bin-trust-function-creators=1")
            .WithEnvironment("MYSQL_ROOT_PASSWORD", TestRootPassword)
            .WithEnvironment("MYSQL_ROOT_HOST", "%")
            .WithCleanUp(true)
            .Build();

        try
        {
            await container.StartAsync().ConfigureAwait(false);
            return container;
        }
        catch
        {
            await container.DisposeAsync().ConfigureAwait(false);
            if (!DockerAvailabilityProbe.IsDaemonAvailable())
            {
                throw SkipException.ForSkip("Docker became unavailable after test discovery; no database was used.");
            }

            throw;
        }
    }

    private static async Task GrantDataLockInspectionAsync(string connectionString)
    {
        var rootConnectionString = new MySqlConnectionStringBuilder(connectionString)
        {
            UserID = "root",
            Password = TestRootPassword
        }.ConnectionString;

        await using var rootConnection = new MySqlConnection(rootConnectionString);
        await rootConnection.OpenAsync().ConfigureAwait(false);
        await rootConnection.ExecuteAsync(
            $"GRANT SELECT ON performance_schema.data_locks TO '{TestDatabaseUsername}'@'%' ").ConfigureAwait(false);
    }

    private static async Task CreateMinimalSchemaAsync(string connectionString)
    {
        var statements = new[]
        {
            @"CREATE TABLE Products (
    Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    Sku VARCHAR(50) NOT NULL,
    Name VARCHAR(200) NOT NULL,
    Barcode VARCHAR(100) NULL,
    Price DECIMAL(18,2) NOT NULL,
    StockQuantity INT NOT NULL,
    MinStockAlertLevel INT NULL,
    ReorderPoint INT NULL,
    MaxStockLevel INT NULL,
    SerialTracked BOOLEAN NOT NULL DEFAULT 0,
    BatchTracked BOOLEAN NOT NULL DEFAULT 0,
    ShelfLifeDays INT NULL,
    IsActive BOOLEAN NOT NULL DEFAULT 1,
    LastAdjustment DATETIME NULL,
    AdjustedBy INT NULL,
    AdjustmentReason VARCHAR(500) NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NULL,
    CreatedBy INT NULL,
    UpdatedBy INT NULL,
    IsDeleted BOOLEAN NOT NULL DEFAULT 0
) ENGINE=InnoDB;",
            @"CREATE TABLE StockTransfers (
    Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    TransferNo VARCHAR(50) NOT NULL UNIQUE,
    FromLocationId INT NOT NULL,
    ToLocationId INT NOT NULL,
    TransferDate DATETIME NOT NULL,
    ReleasedDate DATETIME NULL,
    ReceivedDate DATETIME NULL,
    CancelledDate DATETIME NULL,
    Status VARCHAR(50) NOT NULL,
    Notes VARCHAR(500) NULL,
    CreatedByUserId INT NULL,
    ReleasedByUserId INT NULL,
    ReceivedByUserId INT NULL,
    CancelledByUserId INT NULL,
    CancelReason VARCHAR(500) NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NULL,
    CreatedBy INT NULL,
    UpdatedBy INT NULL,
    IsDeleted BOOLEAN NOT NULL DEFAULT 0
) ENGINE=InnoDB;",
            @"CREATE TABLE StockTransferDetails (
    Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    StockTransferId INT NOT NULL,
    ProductId INT NOT NULL,
    Quantity INT NOT NULL,
    UnitPrice DECIMAL(18,2) NOT NULL,
    ReceivedQuantity INT NULL,
    SerialNumber VARCHAR(100) NULL,
    Notes VARCHAR(500) NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME NULL,
    CreatedBy INT NULL,
    UpdatedBy INT NULL,
    IsDeleted BOOLEAN NOT NULL DEFAULT 0,
    KEY IX_StockTransferDetails_StockTransferId (StockTransferId)
) ENGINE=InnoDB;"
        };

        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        foreach (var statement in statements)
        {
            await connection.ExecuteAsync(statement).ConfigureAwait(false);
        }
    }

    private static async Task<(int ProductId, int TransferId, int DetailId)> SeedInTransitTransferAsync(
        string connectionString,
        string namePrefix)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);

        var suffix = Guid.NewGuid().ToString("N");
        await connection.ExecuteAsync(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, @Name, 12.50, 0, 1, 0);",
            new { Sku = $"TR-{suffix}", Name = $"{namePrefix} product" }).ConfigureAwait(false);
        var productId = await connection.ExecuteScalarAsync<int>("SELECT LAST_INSERT_ID();").ConfigureAwait(false);

        await connection.ExecuteAsync(@"
INSERT INTO StockTransfers (TransferNo, FromLocationId, ToLocationId, TransferDate, ReleasedDate, Status, IsDeleted)
VALUES (@TransferNo, 1, 2, UTC_TIMESTAMP(), UTC_TIMESTAMP(), 'InTransit', 0);",
            new { TransferNo = $"ST-{namePrefix}-{suffix}" }).ConfigureAwait(false);
        var transferId = await connection.ExecuteScalarAsync<int>("SELECT LAST_INSERT_ID();").ConfigureAwait(false);

        await connection.ExecuteAsync(@"
INSERT INTO StockTransferDetails (StockTransferId, ProductId, Quantity, UnitPrice, ReceivedQuantity, IsDeleted)
VALUES (@TransferId, @ProductId, 10, 12.50, 0, 0);",
            new { TransferId = transferId, ProductId = productId }).ConfigureAwait(false);
        var detailId = await connection.ExecuteScalarAsync<int>("SELECT LAST_INSERT_ID();").ConfigureAwait(false);

        return (productId, transferId, detailId);
    }

    private static async Task<(bool First, bool Second)> RunCompetingOperationsAsync(
        string connectionString,
        int transferId,
        Func<Task<bool>> firstOperation,
        Func<Task<bool>> secondOperation)
    {
        await using var blockerConnection = new MySqlConnection(connectionString);
        await blockerConnection.OpenAsync().ConfigureAwait(false);
        await using var blockerTransaction = await blockerConnection.BeginTransactionAsync().ConfigureAwait(false);
        var lockedTransferId = await blockerConnection.QuerySingleAsync<int>(new CommandDefinition(
            "SELECT Id FROM StockTransfers WHERE Id = @TransferId FOR UPDATE",
            new { TransferId = transferId },
            transaction: blockerTransaction)).ConfigureAwait(false);
        Assert.Equal(transferId, lockedTransferId);

        var firstTask = Task.Run(firstOperation);
        var secondTask = Task.Run(secondOperation);
        var observedBothWaiters = false;
        try
        {
            observedBothWaiters = await WaitForTransferRowLockWaitersAsync(
                connectionString,
                expectedWaiters: 2,
                TimeSpan.FromSeconds(10)).ConfigureAwait(false);
        }
        finally
        {
            await blockerTransaction.CommitAsync().ConfigureAwait(false);
        }

        var results = await Task.WhenAll(firstTask, secondTask).WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        Assert.True(observedBothWaiters, "Both transition requests should wait for the transfer-header row lock.");
        return (results[0], results[1]);
    }

    private static async Task<bool> TryCancelAsync(string connectionString, int transferId)
    {
        await using var unitOfWork = new MySqlUnitOfWork(connectionString);
        var service = CreateService(unitOfWork);
        try
        {
            await service.CancelTransferAsync(transferId, 1, "Concurrent cancellation").ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static async Task<bool> TryReceiveAsync(string connectionString, int transferId, int detailId)
    {
        await using var unitOfWork = new MySqlUnitOfWork(connectionString);
        var service = CreateService(unitOfWork);
        try
        {
            await service.ReceiveTransferAsync(
                transferId,
                new[] { (detailId, 10, (string?)null) },
                1).ConfigureAwait(false);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static StockTransferService CreateService(IUnitOfWork unitOfWork)
    {
        var movementService = new Mock<IStockMovementService>();
        movementService.Setup(service => service.AddTransferInMovementAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(),
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StockMovement());
        var auditService = new Mock<IAuditService>();
        auditService.Setup(service => service.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        return new StockTransferService(
            new StockTransferRepository(unitOfWork),
            new StockTransferDetailRepository(unitOfWork),
            new ProductRepository(unitOfWork),
            movementService.Object,
            unitOfWork,
            auditService.Object);
    }

    private static async Task<bool> WaitForTransferRowLockWaitersAsync(
        string connectionString,
        int expectedWaiters,
        TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var waiters = await ReadScalarAsync<int>(connectionString, @"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'StockTransfers'
  AND LOCK_TYPE = 'RECORD'
  AND INDEX_NAME = 'PRIMARY'
  AND LOCK_STATUS = 'WAITING'
LIMIT 1", new { }).ConfigureAwait(false);
            if (waiters >= expectedWaiters)
                return true;

            await Task.Delay(25).ConfigureAwait(false);
        }

        return false;
    }

    private static async Task<T> ReadScalarAsync<T>(string connectionString, string sql, object parameters)
    {
        await using var connection = new MySqlConnection(connectionString);
        await connection.OpenAsync().ConfigureAwait(false);
        var value = await connection.ExecuteScalarAsync<T>(sql, parameters).ConfigureAwait(false);
        return value is null
            ? throw new InvalidOperationException("The test query did not return a scalar value.")
            : value;
    }

    private static int CountSuccesses(bool first, bool second)
    {
        return (first ? 1 : 0) + (second ? 1 : 0);
    }
}
