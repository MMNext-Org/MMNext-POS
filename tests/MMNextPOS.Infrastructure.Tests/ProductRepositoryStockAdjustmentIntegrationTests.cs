using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests;

[Collection(nameof(MySqlContainerCollection))]
public sealed class ProductRepositoryStockAdjustmentIntegrationTests
{
    private readonly MySqlContainerFixture _fixture;

    public ProductRepositoryStockAdjustmentIntegrationTests(MySqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task AdjustStockAsync_ConcurrentIncrementsDoNotLoseUpdates()
    {
        // Never use a caller-supplied or external MySQL instance for this mutation test.
        if (_fixture.Container is null)
            return;

        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var productId = await InsertProductAsync(initialStock: 100);

        await Task.WhenAll(
            AdjustStockAsync(productId, 5),
            AdjustStockAsync(productId, 7));

        Assert.Equal(112, await ScalarAsync<int>(
            "SELECT StockQuantity FROM Products WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = productId }));
    }

    [Fact]
    public async Task AdjustStockAsync_ConcurrentDecrementsNeverCrossTheStockFloor()
    {
        // Never use a caller-supplied or external MySQL instance for this mutation test.
        if (_fixture.Container is null)
            return;

        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var productId = await InsertProductAsync(initialStock: 3);

        var successfulAdjustments = await Task.WhenAll(
            TryAdjustStockAsync(productId, -2),
            TryAdjustStockAsync(productId, -2));

        Assert.Single(successfulAdjustments, succeeded => succeeded);
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT StockQuantity FROM Products WHERE Id = @Id AND IsDeleted = 0 LIMIT 1",
            new { Id = productId }));
    }

    private async Task AdjustStockAsync(int productId, int quantityAdjustment)
    {
        using var scope = _fixture.ServiceProvider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        await repository.AdjustStockAsync(productId, quantityAdjustment, "Concurrent adjustment regression", 1);
    }

    private async Task<bool> TryAdjustStockAsync(int productId, int quantityAdjustment)
    {
        try
        {
            await AdjustStockAsync(productId, quantityAdjustment);
            return true;
        }
        catch (InvalidOperationException exception) when (exception.Message == "Stock cannot go below zero")
        {
            return false;
        }
    }

    private async Task<int> InsertProductAsync(int initialStock)
    {
        var sku = $"ADJ-{Guid.NewGuid():N}";
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Concurrent adjustment regression', 1, @InitialStock, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = sku, InitialStock = initialStock });
    }

    private async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }
}
