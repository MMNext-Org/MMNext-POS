using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class SalesReturnDetailRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SalesReturnDetailRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetByReturnDateRangeAsync_JoinsOriginalProductAndFiltersDateStatusAndDeletedRows()
        {
            // This test must never use an externally configured database. The fixture only
            // sets Container when it starts its own disposable Testcontainers MySQL instance.
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N");
            var fromDate = new DateTime(2026, 11, 1, 0, 0, 0);
            var toDate = new DateTime(2026, 11, 30, 23, 59, 59);
            int customerId;
            int productId;
            int saleDetailId;
            var expectedDetailIds = new List<int>();

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await using var transaction = await connection.BeginTransactionAsync();

                customerId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, 'Return Query Customer', '1 Test St', '555-0100', @Email, 1, 0);
SELECT LAST_INSERT_ID();", new
                {
                    Code = $"R-{suffix[..12]}",
                    Email = $"return-{suffix}@test.local"
                }, transaction);

                productId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, @Name, 12.50, 20, 1, 0);
SELECT LAST_INSERT_ID();", new
                {
                    Sku = $"RETURN-SKU-{suffix}",
                    Name = $"Return Source Product {suffix}"
                }, transaction);

                var saleId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, Status, IsDeleted)
VALUES (@CustomerId, @SaleDate, 25.00, 'Completed', 0);
SELECT LAST_INSERT_ID();", new
                {
                    CustomerId = customerId,
                    SaleDate = fromDate.AddDays(1)
                }, transaction);

                saleDetailId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO SaleDetails (SaleId, ProductId, Quantity, UnitPrice, IsDeleted)
VALUES (@SaleId, @ProductId, 2, 12.50, 0);
SELECT LAST_INSERT_ID();", new
                {
                    SaleId = saleId,
                    ProductId = productId
                }, transaction);

                var atStartReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-START-{suffix}", fromDate, "Completed", false);
                expectedDetailIds.Add(await InsertReturnDetailAsync(
                    connection, transaction, atStartReturnId, saleDetailId, productId, 1, 12.50m, false));
                _ = await InsertReturnDetailAsync(
                    connection, transaction, atStartReturnId, saleDetailId, productId, 1, 12.50m, true);

                var atEndReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-END-{suffix}", toDate, "Completed", false);
                expectedDetailIds.Add(await InsertReturnDetailAsync(
                    connection, transaction, atEndReturnId, saleDetailId, productId, 1, 12.50m, false));

                var beforeRangeReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-BEFORE-{suffix}", fromDate.AddSeconds(-1), "Completed", false);
                _ = await InsertReturnDetailAsync(
                    connection, transaction, beforeRangeReturnId, saleDetailId, productId, 1, 12.50m, false);

                var afterRangeReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-AFTER-{suffix}", toDate.AddSeconds(1), "Completed", false);
                _ = await InsertReturnDetailAsync(
                    connection, transaction, afterRangeReturnId, saleDetailId, productId, 1, 12.50m, false);

                var activeReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-ACTIVE-{suffix}", fromDate.AddDays(2), "Active", false);
                _ = await InsertReturnDetailAsync(
                    connection, transaction, activeReturnId, saleDetailId, productId, 1, 12.50m, false);

                var deletedReturnId = await InsertReturnHeaderAsync(
                    connection, transaction, saleId, customerId, $"RET-DELETED-{suffix}", fromDate.AddDays(3), "Completed", true);
                _ = await InsertReturnDetailAsync(
                    connection, transaction, deletedReturnId, saleDetailId, productId, 1, 12.50m, false);

                await transaction.CommitAsync();
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISalesReturnDetailRepository>();

            var results = await repository.GetByReturnDateRangeAsync(fromDate, toDate);

            Assert.Equal(expectedDetailIds.OrderBy(id => id), results.Select(detail => detail.Id).OrderBy(id => id));
            Assert.All(results, detail =>
            {
                Assert.Equal(saleDetailId, detail.SaleDetailId);
                Assert.Equal(productId, detail.ProductId);
                Assert.NotNull(detail.Product);
                Assert.Equal(productId, detail.Product.Id);
                Assert.Equal($"RETURN-SKU-{suffix}", detail.Product.Sku);
                Assert.Equal($"Return Source Product {suffix}", detail.Product.Name);
            });

            // Do not assert LineTotal: migration 020 backfills historical return lines as
            // Quantity * UnitPrice, which cannot prove the actual refunded amount for old rows.
        }

        private static async Task<int> InsertReturnHeaderAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int saleId,
            int customerId,
            string returnNo,
            DateTime returnDate,
            string status,
            bool isDeleted)
        {
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO SalesReturns (ReturnNo, SaleId, CustomerId, ReturnDate, TotalAmount, Status, IsDeleted)
VALUES (@ReturnNo, @SaleId, @CustomerId, @ReturnDate, 12.50, @Status, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                ReturnNo = returnNo,
                SaleId = saleId,
                CustomerId = customerId,
                ReturnDate = returnDate,
                Status = status,
                IsDeleted = isDeleted
            }, transaction);
        }

        private static async Task<int> InsertReturnDetailAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int salesReturnId,
            int saleDetailId,
            int productId,
            int quantity,
            decimal unitPrice,
            bool isDeleted)
        {
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO SalesReturnDetails (SalesReturnId, SaleDetailId, ProductId, Quantity, UnitPrice, IsDeleted)
VALUES (@SalesReturnId, @SaleDetailId, @ProductId, @Quantity, @UnitPrice, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                SalesReturnId = salesReturnId,
                SaleDetailId = saleDetailId,
                ProductId = productId,
                Quantity = quantity,
                UnitPrice = unitPrice,
                IsDeleted = isDeleted
            }, transaction);
        }
    }
}
