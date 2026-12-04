using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public class SaleRepositoryRecentSalesIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SaleRepositoryRecentSalesIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task InitializeDatabaseAsync()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
        }

        private async Task<int> SeedCustomerAsync()
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var customerId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, 'Recent Sales Test Customer', '1 Test St', '555-0001', 'recent@test.local', 1, 0);
SELECT LAST_INSERT_ID();", new { Code = $"RECENT-{Guid.NewGuid():N}" });
            return checked((int)customerId);
        }

        private async Task<int> InsertLocationAsync(string code)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var locationId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Locations (Code, Name, IsActive, IsDeleted)
VALUES (@Code, @Name, 1, 0);
SELECT LAST_INSERT_ID();", new { Code = code, Name = code });
            return checked((int)locationId);
        }

        private async Task<int> InsertSaleAsync(
            int customerId,
            DateTime saleDate,
            string? status = "Completed",
            int? locationId = null,
            bool isDeleted = false)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var saleId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, Status, LocationId, IsDeleted)
VALUES (@CustomerId, @SaleDate, 1.00, @Status, @LocationId, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                CustomerId = customerId,
                SaleDate = saleDate,
                Status = status,
                LocationId = locationId,
                IsDeleted = isDeleted
            });
            return checked((int)saleId);
        }

        [Fact]
        public async Task GetRecentAsync_OrdersTiesByIdAndAppliesLimit()
        {
            await InitializeDatabaseAsync();
            var customerId = await SeedCustomerAsync();
            var olderDate = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
            var tiedDate = olderDate.AddMinutes(1);
            await InsertSaleAsync(customerId, olderDate);
            var earlierTieId = await InsertSaleAsync(customerId, tiedDate);
            var latestTieId = await InsertSaleAsync(customerId, tiedDate);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var recent = await repository.GetRecentAsync(count: 2);

            Assert.Equal(new[] { latestTieId, earlierTieId }, recent.Select(sale => sale.Id));
        }

        [Fact]
        public async Task GetRecentAsync_ReturnsOnlyNonDeletedPostedSales()
        {
            await InitializeDatabaseAsync();
            var customerId = await SeedCustomerAsync();
            var saleDate = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
            var completedId = await InsertSaleAsync(customerId, saleDate, status: "Completed");
            var partiallyReturnedId = await InsertSaleAsync(customerId, saleDate, status: "PartiallyReturned");
            var returnedId = await InsertSaleAsync(customerId, saleDate, status: "Returned");
            await InsertSaleAsync(customerId, saleDate, status: "Draft");
            await InsertSaleAsync(customerId, saleDate, status: "Voided");
            await InsertSaleAsync(customerId, saleDate, status: "Hold");
            await InsertSaleAsync(customerId, saleDate, status: "Cancelled");
            await InsertSaleAsync(customerId, saleDate, status: null);
            await InsertSaleAsync(customerId, saleDate, status: "Completed", isDeleted: true);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var recent = await repository.GetRecentAsync(count: 20);

            Assert.Equal(
                new[] { completedId, partiallyReturnedId, returnedId }.OrderBy(id => id),
                recent.Select(sale => sale.Id).OrderBy(id => id));
            Assert.Equal(
                new[] { "Completed", "PartiallyReturned", "Returned" }.OrderBy(status => status),
                recent.Select(sale => sale.Status).OrderBy(status => status));
        }

        [Fact]
        public async Task GetRecentAsync_FiltersByLocationAndNullIncludesAllLocations()
        {
            await InitializeDatabaseAsync();
            var customerId = await SeedCustomerAsync();
            var firstLocationId = await InsertLocationAsync($"RECENT-LOC-{Guid.NewGuid():N}");
            var secondLocationId = await InsertLocationAsync($"RECENT-LOC-{Guid.NewGuid():N}");
            var saleDate = new DateTime(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);
            var firstLocationSaleId = await InsertSaleAsync(customerId, saleDate, locationId: firstLocationId);
            var secondLocationSaleId = await InsertSaleAsync(customerId, saleDate, locationId: secondLocationId);
            var unassignedSaleId = await InsertSaleAsync(customerId, saleDate);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var locationSales = await repository.GetRecentAsync(count: 20, locationId: firstLocationId, cancellationToken: CancellationToken.None);
            var allLocationSales = await repository.GetRecentAsync(count: 20, locationId: null, cancellationToken: CancellationToken.None);

            Assert.Equal(new[] { firstLocationSaleId }, locationSales.Select(sale => sale.Id));
            Assert.Equal(
                new[] { firstLocationSaleId, secondLocationSaleId, unassignedSaleId }.OrderBy(id => id),
                allLocationSales.Select(sale => sale.Id).OrderBy(id => id));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task GetRecentAsync_NonPositiveLimit_ReturnsEmptyWithoutQuerying(int count)
        {
            await InitializeDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var recent = await repository.GetRecentAsync(count);

            Assert.Empty(recent);
        }

        [Fact]
        public async Task GetRecentAsync_CanceledToken_PropagatesCancellation()
        {
            await InitializeDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => repository.GetRecentAsync(cancellationToken: cancellationSource.Token));
        }
    }
}
