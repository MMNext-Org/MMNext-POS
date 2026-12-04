using System;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit.Sdk;

namespace MMNextPOS.Infrastructure.Tests;

[Collection(nameof(MySqlContainerCollection))]
public sealed class ProductRepositoryUpdateIntegrationTests
{
    private readonly MySqlContainerFixture _fixture;

    public ProductRepositoryUpdateIntegrationTests(MySqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task UpdateAsync_LeavesCurrentStockUntouchedWhileUpdatingCatalogFields()
    {
        if (_fixture.Container is null)
            throw SkipException.ForSkip("Product update integration tests require a disposable Testcontainers MySQL database.");

        await _fixture.ResetDatabaseAsync();
        await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        var productId = await InsertProductAsync(initialStock: 10);

        using var scope = _fixture.ServiceProvider.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IProductRepository>();
        var staleProduct = await repository.GetByIdAsync(productId)
            ?? throw new InvalidOperationException($"Product {productId} was not found after insertion.");

        await repository.AdjustStockAsync(productId, 5, "Concurrent stock movement", 1);

        staleProduct.Name = "Updated catalog name";
        staleProduct.Price = 25m;
        staleProduct.StockQuantity = 0;
        await repository.UpdateAsync(staleProduct);

        var updatedProduct = await repository.GetByIdAsync(productId);
        Assert.NotNull(updatedProduct);
        Assert.Equal("Updated catalog name", updatedProduct.Name);
        Assert.Equal(25m, updatedProduct.Price);
        Assert.Equal(15, updatedProduct.StockQuantity);
    }

    private async Task<int> InsertProductAsync(int initialStock)
    {
        var sku = $"UPD-{Guid.NewGuid():N}";
        await using var connection = new MySqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Product update stock regression', 10, @InitialStock, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = sku, InitialStock = initialStock });
    }
}
