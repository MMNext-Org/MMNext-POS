using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// Integration tests for product search (Phase 2b — Search Parity).
    /// Uses the shared MySQL container via MySqlContainerFixture.
    /// Each test resets the database to a clean state via fixture.ResetDatabaseAsync()
    /// then runs migrations from scratch.
    /// </summary>
    [Collection(nameof(MySqlContainerCollection))]
    public class ProductSearchIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public ProductSearchIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task ResetAndMigrateAsync()
        {
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            await dbInit.InitializeAsync();
        }

        private async Task SeedProductsAsync()
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            const string sql = @"
INSERT INTO Products (Sku, Name, Barcode, Price, StockQuantity, IsActive, IsDeleted, CreatedAt)
VALUES
    (@sku1, @name1, @barcode1, 10.00, 50, 1, 0, UTC_TIMESTAMP()),
    (@sku2, @name2, @barcode2, 20.00, 30, 1, 0, UTC_TIMESTAMP()),
    (@sku3, @name3, @barcode3, 15.00, 100, 1, 0, UTC_TIMESTAMP()),
    (@sku4, @name4, @barcode4, 25.00, 10, 0, 0, UTC_TIMESTAMP()),
    (@sku5, @name5, @barcode5, 30.00, 5, 1, 1, UTC_TIMESTAMP())";

            await conn.ExecuteAsync(sql, new
            {
                sku1 = "WIDGET-001",
                name1 = "Blue Widget",
                barcode1 = "1000000001",
                sku2 = "WIDGET-002",
                name2 = "Red Widget",
                barcode2 = "1000000002",
                sku3 = "GADGET-001",
                name3 = "Silver Gadget",
                barcode3 = "1000000003",
                sku4 = "DISCONTINUED",
                name4 = "Old Discontinued Item",
                barcode4 = "1000000004",
                sku5 = "DELETED-001",
                name5 = "Deleted Product",
                barcode5 = "1000000005"
            });
        }

        [Fact]
        public async Task SearchAsync_MatchesAcrossSkuNameAndBarcode()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act - search by SKU fragment
            var bySku = await productRepo.SearchAsync("WIDGET", 0, 10);
            // Act - search by name fragment
            var byName = await productRepo.SearchAsync("Gadget", 0, 10);
            // Act - search by barcode fragment
            var byBarcode = await productRepo.SearchAsync("1000000001", 0, 10);

            // Assert
            Assert.Equal(2, bySku.Count);
            Assert.True(bySku.All(p => p.Sku.Contains("WIDGET", StringComparison.OrdinalIgnoreCase)));

            Assert.Single(byName);
            Assert.Equal("Silver Gadget", byName[0].Name);

            Assert.Single(byBarcode);
            Assert.Equal("1000000001", byBarcode[0].Barcode);
        }

        [Fact]
        public async Task SearchAsync_OrderedBySku()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act - search for "001" which matches SKU and barcode of multiple products
            var results = await productRepo.SearchAsync("001", 0, 10);

            // Assert - results should be ordered by Sku
            var skus = results.Select(p => p.Sku).ToList();
            Assert.True(skus.SequenceEqual(skus.OrderBy(s => s, StringComparer.OrdinalIgnoreCase)),
                $"Expected SKUs ordered, got: {string.Join(", ", skus)}");
        }

        [Fact]
        public async Task SearchAsync_PaginationLimitsResults()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act - first page (skip 0, take 2)
            var page1 = await productRepo.SearchAsync("WIDGET", 0, 2);
            // Act - second page (skip 2, take 2)
            var page2 = await productRepo.SearchAsync("WIDGET", 2, 2);

            // Assert
            Assert.Equal(2, page1.Count);
            Assert.Equal(2, page2.Count);
            // Pages should not overlap
            Assert.DoesNotContain(page1, p => page2.Any(p2 => p2.Id == p.Id));
        }

        [Fact]
        public async Task SearchAsync_FiltersOutInactiveAndDeleted()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act - search for "Item" matches both "Old Discontinued Item" (IsActive=0) and "Deleted Product" (IsDeleted=1)
            var results = await productRepo.SearchAsync("Item", 0, 10);

            // Assert - both should be filtered out
            Assert.Empty(results);
        }

        [Fact]
        public async Task GetByBarcodeAsync_ExactMatch_ReturnsProduct()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act
            var result = await productRepo.GetByBarcodeAsync("1000000002");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("1000000002", result.Barcode);
            Assert.Equal("WIDGET-002", result.Sku);
            Assert.Equal("Red Widget", result.Name);
        }

        [Fact]
        public async Task GetByBarcodeAsync_NoMatch_ReturnsNull()
        {
            // Arrange
            await ResetAndMigrateAsync();
            await SeedProductsAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act
            var result = await productRepo.GetByBarcodeAsync("9999999999");

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task GetByBarcodeAsync_EmptyBarcode_ReturnsNull()
        {
            // Arrange
            await ResetAndMigrateAsync();

            using var scope = _fixture.ServiceProvider.CreateScope();
            var productRepo = scope.ServiceProvider.GetRequiredService<MMNextPOS.Infrastructure.Repositories.IProductRepository>();

            // Act
            var result = await productRepo.GetByBarcodeAsync(string.Empty);

            // Assert
            Assert.Null(result);
        }
    }
}
