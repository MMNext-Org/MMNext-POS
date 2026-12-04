using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class SalesSummaryByCustomerRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SalesSummaryByCustomerRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetBySaleDateRangeAsync_UsesHalfOpenUtcRangeAndReturnsOnlyPostedActiveSales()
        {
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N");
            var fromDateInclusiveUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDateExclusiveUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var expectedSaleIds = new List<int>();
            var customerName = $"Summary Customer {suffix}";
            var deletedCustomerName = $"Deleted Summary Customer {suffix}";
            int customerId;
            int deletedCustomerId;

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await using var transaction = await connection.BeginTransactionAsync();

                customerId = await InsertCustomerAsync(connection, transaction, suffix, customerName, isDeleted: false);
                deletedCustomerId = await InsertCustomerAsync(connection, transaction, suffix, deletedCustomerName, isDeleted: true);

                expectedSaleIds.Add(await InsertSaleAsync(
                    connection, transaction, suffix, "start", customerId, fromDateInclusiveUtc, 10m, "Completed", isDeleted: false));
                expectedSaleIds.Add(await InsertSaleAsync(
                    connection, transaction, suffix, "partial", customerId, toDateExclusiveUtc.AddSeconds(-1), 20m, "PartiallyReturned", isDeleted: false));
                expectedSaleIds.Add(await InsertSaleAsync(
                    connection, transaction, suffix, "returned", deletedCustomerId, fromDateInclusiveUtc.AddDays(4), 30m, "Returned", isDeleted: false));
                expectedSaleIds.Add(await InsertSaleAsync(
                    connection, transaction, suffix, "walkin", null, fromDateInclusiveUtc.AddDays(5), 40m, "Completed", isDeleted: false));

                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "end", customerId, toDateExclusiveUtc, 50m, "Completed", isDeleted: false);
                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "before", customerId, fromDateInclusiveUtc.AddSeconds(-1), 60m, "Completed", isDeleted: false);
                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "voided", customerId, fromDateInclusiveUtc.AddDays(1), 70m, "Voided", isDeleted: false);
                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "draft", customerId, fromDateInclusiveUtc.AddDays(1), 80m, "Draft", isDeleted: false);
                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "cancelled", customerId, fromDateInclusiveUtc.AddDays(1), 90m, "Cancelled", isDeleted: false);
                _ = await InsertSaleAsync(
                    connection, transaction, suffix, "deleted", customerId, fromDateInclusiveUtc.AddDays(1), 100m, "Completed", isDeleted: true);

                await transaction.CommitAsync();
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var results = await repository.GetBySaleDateRangeAsync(fromDateInclusiveUtc, toDateExclusiveUtc);

            Assert.Equal(expectedSaleIds.OrderBy(id => id), results.Select(sale => sale.Id).OrderBy(id => id));
            Assert.All(results.Where(sale => sale.CustomerId == customerId), sale => Assert.Equal(customerName, sale.CustomerName));
            Assert.Equal($"{deletedCustomerName} (deleted)", Assert.Single(results, sale => sale.CustomerId == deletedCustomerId).CustomerName);
            var walkIn = Assert.Single(results, sale => sale.CustomerId == null);
            Assert.Null(walkIn.CustomerName);
            Assert.Contains(results, sale => sale.Status == "Returned");
        }

        [Fact]
        public async Task GetCompletedBySaleDateRangeAsync_UsesSaleCohortAndOnlyCompletedActiveReturns()
        {
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N");
            var fromDateInclusiveUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDateExclusiveUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var expectedReturnSaleIds = new List<int>();
            int completedSaleId;

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await using var transaction = await connection.BeginTransactionAsync();
                var customerId = await InsertCustomerAsync(connection, transaction, suffix, $"Return Customer {suffix}", isDeleted: false);

                completedSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-completed", customerId, fromDateInclusiveUtc, 20m, "Completed", isDeleted: false);
                var partialSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-partial", customerId, fromDateInclusiveUtc.AddDays(1), 30m, "PartiallyReturned", isDeleted: false);
                var returnedSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-returned", customerId, fromDateInclusiveUtc.AddDays(2), 40m, "Returned", isDeleted: false);
                var voidedSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-voided", customerId, fromDateInclusiveUtc.AddDays(3), 50m, "Voided", isDeleted: false);
                var deletedSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-deleted-sale", customerId, fromDateInclusiveUtc.AddDays(4), 60m, "Returned", isDeleted: true);
                var outsideSaleId = await InsertSaleAsync(
                    connection, transaction, suffix, "return-outside", customerId, toDateExclusiveUtc, 70m, "Completed", isDeleted: false);

                await InsertSalesReturnAsync(connection, transaction, suffix, "completed-late", completedSaleId, customerId,
                    new DateTime(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc), 5m, "Completed", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "partial", partialSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(8), 7m, "Completed", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "returned", returnedSaleId, customerId,
                    new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), 25m, "Completed", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "pending", completedSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(9), 11m, "Pending", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "deleted-return", completedSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(10), 13m, "Completed", isDeleted: true);
                await InsertSalesReturnAsync(connection, transaction, suffix, "voided-sale", voidedSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(11), 17m, "Completed", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "deleted-sale", deletedSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(12), 19m, "Completed", isDeleted: false);
                await InsertSalesReturnAsync(connection, transaction, suffix, "outside-sale", outsideSaleId, customerId,
                    fromDateInclusiveUtc.AddDays(13), 23m, "Completed", isDeleted: false);
                expectedReturnSaleIds.Add(completedSaleId);
                expectedReturnSaleIds.Add(partialSaleId);
                expectedReturnSaleIds.Add(returnedSaleId);

                await transaction.CommitAsync();
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISalesReturnRepository>();

            var results = await repository.GetCompletedBySaleDateRangeAsync(fromDateInclusiveUtc, toDateExclusiveUtc);

            Assert.Equal(expectedReturnSaleIds.OrderBy(id => id), results.Select(salesReturn => salesReturn.SaleId).OrderBy(id => id));
            Assert.Equal(37m, results.Sum(salesReturn => salesReturn.TotalAmount));
            Assert.All(results, salesReturn => Assert.Equal("Completed", salesReturn.Status));
            Assert.All(results, salesReturn => Assert.False(salesReturn.IsDeleted));
            Assert.Contains(results, salesReturn => salesReturn.SaleId == completedSaleId
                && salesReturn.ReturnDate >= toDateExclusiveUtc);
        }

        private static async Task<int> InsertCustomerAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            string suffix,
            string name,
            bool isDeleted)
        {
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, @Name, '1 Test St', '555-0100', @Email, @IsActive, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                Code = $"C-{suffix[..12]}-{(isDeleted ? "D" : "A")}",
                Name = name,
                Email = $"summary-{(isDeleted ? "deleted" : "active")}-{suffix}@test.local",
                IsActive = !isDeleted,
                IsDeleted = isDeleted
            }, transaction);
        }

        private static async Task<int> InsertSaleAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            string suffix,
            string label,
            int? customerId,
            DateTime saleDate,
            decimal totalAmount,
            string status,
            bool isDeleted)
        {
            return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Sales (InvoiceNo, CustomerId, SaleDate, TotalAmount, Status, IsDeleted)
VALUES (@InvoiceNo, @CustomerId, @SaleDate, @TotalAmount, @Status, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                InvoiceNo = $"CS-{suffix[..12]}-{label}",
                CustomerId = customerId,
                SaleDate = saleDate,
                TotalAmount = totalAmount,
                Status = status,
                IsDeleted = isDeleted
            }, transaction);
        }

        private static async Task InsertSalesReturnAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            string suffix,
            string label,
            int saleId,
            int customerId,
            DateTime returnDate,
            decimal totalAmount,
            string status,
            bool isDeleted)
        {
            await connection.ExecuteAsync(@"
INSERT INTO SalesReturns (ReturnNo, SaleId, CustomerId, ReturnDate, TotalAmount, Status, IsDeleted)
VALUES (@ReturnNo, @SaleId, @CustomerId, @ReturnDate, @TotalAmount, @Status, @IsDeleted);", new
            {
                ReturnNo = $"SRET-{suffix[..12]}-{label}",
                SaleId = saleId,
                CustomerId = customerId,
                ReturnDate = returnDate,
                TotalAmount = totalAmount,
                Status = status,
                IsDeleted = isDeleted
            }, transaction);
        }
    }
}
