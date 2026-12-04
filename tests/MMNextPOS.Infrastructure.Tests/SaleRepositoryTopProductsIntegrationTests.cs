using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class SaleRepositoryTopProductsIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SaleRepositoryTopProductsIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetTopSellingProductsAsync_NetsCompletedReturnsAndFiltersPostedSalesLocationAndRange()
        {
            // This regression must never write to a configured external database.
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N");
            var fromDateInclusiveUtc = DateTime.UtcNow.Date.AddDays(-29);
            var toDateExclusiveUtc = DateTime.UtcNow.Date.AddDays(1);
            var customerId = await InsertCustomerAsync(suffix);
            var firstLocationId = await InsertLocationAsync($"TOP-LOC-{suffix[..8]}-A");
            var secondLocationId = await InsertLocationAsync($"TOP-LOC-{suffix[..8]}-B");
            var pencilProductId = await InsertProductAsync(suffix, "Pencils");
            var readerProductId = await InsertProductAsync(suffix, "Readers");
            var otherLocationProductId = await InsertProductAsync(suffix, "Blocks");
            var voidedProductId = await InsertProductAsync(suffix, "Voided item");
            var outsideRangeProductId = await InsertProductAsync(suffix, "Older item");

            var pencilSaleId = await InsertSaleAsync(customerId, fromDateInclusiveUtc.AddDays(1), "Completed", firstLocationId);
            var pencilSaleDetailId = await InsertSaleDetailAsync(pencilSaleId, pencilProductId, 5);
            var readerSaleId = await InsertSaleAsync(customerId, fromDateInclusiveUtc.AddDays(2), "PartiallyReturned", firstLocationId);
            var readerSaleDetailId = await InsertSaleDetailAsync(readerSaleId, readerProductId, 4);
            var otherLocationSaleId = await InsertSaleAsync(customerId, fromDateInclusiveUtc.AddDays(3), "Completed", secondLocationId);
            await InsertSaleDetailAsync(otherLocationSaleId, otherLocationProductId, 20);
            var voidedSaleId = await InsertSaleAsync(customerId, fromDateInclusiveUtc.AddDays(4), "Voided", firstLocationId);
            await InsertSaleDetailAsync(voidedSaleId, voidedProductId, 40);
            var outsideRangeSaleId = await InsertSaleAsync(customerId, fromDateInclusiveUtc.AddTicks(-1), "Completed", firstLocationId);
            await InsertSaleDetailAsync(outsideRangeSaleId, outsideRangeProductId, 50);

            var lateCompletedReturnId = await InsertReturnAsync(
                suffix, pencilSaleId, customerId, toDateExclusiveUtc.AddDays(2), "Completed", isDeleted: false);
            await InsertReturnDetailAsync(lateCompletedReturnId, pencilSaleDetailId, pencilProductId, quantity: 2);
            var activeReturnId = await InsertReturnAsync(
                suffix, readerSaleId, customerId, fromDateInclusiveUtc.AddDays(5), "Active", isDeleted: false);
            await InsertReturnDetailAsync(activeReturnId, readerSaleDetailId, readerProductId, quantity: 3);
            var deletedCompletedReturnId = await InsertReturnAsync(
                suffix, readerSaleId, customerId, fromDateInclusiveUtc.AddDays(6), "Completed", isDeleted: true);
            await InsertReturnDetailAsync(deletedCompletedReturnId, readerSaleDetailId, readerProductId, quantity: 1);
            var mismatchedReturnId = await InsertReturnAsync(
                suffix, readerSaleId, customerId, fromDateInclusiveUtc.AddDays(7), "Completed", isDeleted: false);
            await InsertReturnDetailAsync(mismatchedReturnId, pencilSaleDetailId, pencilProductId, quantity: 5);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();
            var branchProducts = await repository.GetTopSellingProductsAsync(
                fromDateInclusiveUtc,
                toDateExclusiveUtc,
                firstLocationId,
                maxRecords: 10);

            Assert.Collection(
                branchProducts,
                product => Assert.Equal((readerProductId, "Readers", 4L), (product.ProductId, product.ProductName, product.QuantitySold)),
                product => Assert.Equal((pencilProductId, "Pencils", 3L), (product.ProductId, product.ProductName, product.QuantitySold)));

            var allLocationsLimited = await repository.GetTopSellingProductsAsync(
                fromDateInclusiveUtc,
                toDateExclusiveUtc,
                locationId: null,
                maxRecords: 1);
            var topAcrossLocations = Assert.Single(allLocationsLimited);
            Assert.Equal(otherLocationProductId, topAcrossLocations.ProductId);
            Assert.Equal(20L, topAcrossLocations.QuantitySold);
        }

        private async Task<int> InsertCustomerAsync(string suffix)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, 'Top Products Test Customer', '1 Test St', '555-0001', @Email, 1, 0);
SELECT LAST_INSERT_ID();", new
            {
                Code = $"TOP-{suffix[..10]}",
                Email = $"top-{suffix}@test.local"
            });
        }

        private async Task<int> InsertLocationAsync(string code)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Locations (Code, Name, IsActive, IsDeleted)
VALUES (@Code, @Code, 1, 0);
SELECT LAST_INSERT_ID();", new { Code = code });
        }

        private async Task<int> InsertProductAsync(string suffix, string name)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, @Name, 10.00, 100, 1, 0);
SELECT LAST_INSERT_ID();", new
            {
                Sku = $"TOP-{suffix}-{name.Replace(' ', '-')}",
                Name = name
            });
        }

        private async Task<int> InsertSaleAsync(int customerId, DateTime saleDateUtc, string status, int locationId)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, Status, LocationId, IsDeleted)
VALUES (@CustomerId, @SaleDate, 100.00, @Status, @LocationId, 0);
SELECT LAST_INSERT_ID();", new
            {
                CustomerId = customerId,
                SaleDate = saleDateUtc,
                Status = status,
                LocationId = locationId
            });
        }

        private async Task<int> InsertSaleDetailAsync(int saleId, int productId, int quantity)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO SaleDetails (SaleId, ProductId, Quantity, UnitPrice, DiscountAmount, TaxAmount, LineTotal, DiscountPercentage, IsDeleted)
VALUES (@SaleId, @ProductId, @Quantity, 10.00, 0.00, 0.00, @LineTotal, 0.00, 0);
SELECT LAST_INSERT_ID();", new
            {
                SaleId = saleId,
                ProductId = productId,
                Quantity = quantity,
                LineTotal = quantity * 10.00m
            });
        }

        private async Task<int> InsertReturnAsync(
            string suffix,
            int saleId,
            int customerId,
            DateTime returnDateUtc,
            string status,
            bool isDeleted)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO SalesReturns (ReturnNo, SaleId, CustomerId, ReturnDate, TotalAmount, Status, IsDeleted)
VALUES (@ReturnNo, @SaleId, @CustomerId, @ReturnDate, 20.00, @Status, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                ReturnNo = $"TOP-RET-{suffix[..10]}-{Guid.NewGuid():N}"[..50],
                SaleId = saleId,
                CustomerId = customerId,
                ReturnDate = returnDateUtc,
                Status = status,
                IsDeleted = isDeleted
            });
        }

        private async Task InsertReturnDetailAsync(int returnId, int saleDetailId, int productId, int quantity)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            await connection.ExecuteAsync(@"
INSERT INTO SalesReturnDetails (SalesReturnId, SaleDetailId, ProductId, Quantity, UnitPrice, LineTotal, IsDeleted)
VALUES (@SalesReturnId, @SaleDetailId, @ProductId, @Quantity, 10.00, @LineTotal, 0);", new
            {
                SalesReturnId = returnId,
                SaleDetailId = saleDetailId,
                ProductId = productId,
                Quantity = quantity,
                LineTotal = quantity * 10.00m
            });
        }
    }
}
