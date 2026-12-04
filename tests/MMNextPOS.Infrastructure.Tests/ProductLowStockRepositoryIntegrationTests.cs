using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class ProductLowStockRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public ProductLowStockRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetLowStockProductsAsync_UsesProductThresholdAndFallbackAndBoundsResults()
        {
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N")[..8];
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                const string insertProduct = @"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, MinStockAlertLevel, IsDeleted)
VALUES (@Sku, @Name, 1, @StockQuantity, @IsActive, @MinStockAlertLevel, @IsDeleted)";
                var productsToInsert = new[]
                {
                    new { Sku = $"L-{suffix}-01", Name = "Most urgent", StockQuantity = 0, IsActive = true, MinStockAlertLevel = (int?)1, IsDeleted = false },
                    new { Sku = $"L-{suffix}-02", Name = "Custom threshold boundary", StockQuantity = 3, IsActive = true, MinStockAlertLevel = (int?)3, IsDeleted = false },
                    new { Sku = $"L-{suffix}-03", Name = "Fallback threshold boundary", StockQuantity = 5, IsActive = true, MinStockAlertLevel = (int?)null, IsDeleted = false },
                    new { Sku = $"L-{suffix}-04", Name = "Custom threshold above fallback", StockQuantity = 6, IsActive = true, MinStockAlertLevel = (int?)7, IsDeleted = false },
                    new { Sku = $"L-{suffix}-05", Name = "Above custom threshold", StockQuantity = 4, IsActive = true, MinStockAlertLevel = (int?)3, IsDeleted = false },
                    new { Sku = $"L-{suffix}-06", Name = "Inactive product", StockQuantity = 1, IsActive = false, MinStockAlertLevel = (int?)4, IsDeleted = false },
                    new { Sku = $"L-{suffix}-07", Name = "Deleted product", StockQuantity = 1, IsActive = true, MinStockAlertLevel = (int?)4, IsDeleted = true }
                };

                await connection.ExecuteAsync(insertProduct, productsToInsert);
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IProductRepository>();

            var allLowStockProducts = await repository.GetLowStockProductsAsync();
            Assert.Equal(
                new[] { "Most urgent", "Custom threshold boundary", "Fallback threshold boundary", "Custom threshold above fallback" },
                allLowStockProducts.Select(product => product.Name));

            var boundedProducts = await repository.GetLowStockProductsAsync(maxRecords: 3);
            Assert.Equal(
                new[] { "Most urgent", "Custom threshold boundary", "Fallback threshold boundary" },
                boundedProducts.Select(product => product.Name));

            var overrideProducts = await repository.GetLowStockProductsAsync(minStockAlertLevel: 1);
            Assert.Equal(new[] { "Most urgent" }, overrideProducts.Select(product => product.Name));

            var negativeLimitProducts = await repository.GetLowStockProductsAsync(maxRecords: -1);
            Assert.Empty(negativeLimitProducts);
        }
    }
}
