using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public class SaleRepositoryTodayTotalIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SaleRepositoryTodayTotalIntegrationTests(MySqlContainerFixture fixture)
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
            var code = $"KPI-{Guid.NewGuid():N}"[..20];
            var customerId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, 'Today Total Test Customer', '1 Test St', '555-0001', 'today-total@test.local', 1, 0);
SELECT LAST_INSERT_ID();", new { Code = code });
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

        private async Task InsertSaleAsync(
            int customerId,
            DateTime saleDate,
            decimal totalAmount,
            string? status = "Completed",
            int? locationId = null,
            bool isDeleted = false)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            await connection.ExecuteAsync(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, Status, LocationId, IsDeleted)
VALUES (@CustomerId, @SaleDate, @TotalAmount, @Status, @LocationId, @IsDeleted);", new
            {
                CustomerId = customerId,
                SaleDate = saleDate,
                TotalAmount = totalAmount,
                Status = status,
                LocationId = locationId,
                IsDeleted = isDeleted
            });
        }

        [Fact]
        public async Task GetTodayTotalAsync_FiltersLocationAndPostedStatuses_AndNullKeepsAllLocations()
        {
            await InitializeDatabaseAsync();
            var customerId = await SeedCustomerAsync();
            var firstLocationId = await InsertLocationAsync($"KPI-LOC-{Guid.NewGuid():N}");
            var secondLocationId = await InsertLocationAsync($"KPI-LOC-{Guid.NewGuid():N}");
            var todayUtc = DateTime.UtcNow.Date;

            await InsertSaleAsync(customerId, todayUtc.AddHours(1), 10m, "Completed", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(2), 20m, "PartiallyReturned", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(3), 30m, "Returned", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(4), 40m, "Draft", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(5), 41m, "Voided", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(6), 42m, "Hold", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(7), 43m, "Cancelled", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(8), 44m, null, firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(9), 50m, "Completed", firstLocationId, isDeleted: true);
            await InsertSaleAsync(customerId, todayUtc.AddHours(10), 80m, "Completed", secondLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(11), 90m, "PartiallyReturned", secondLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(12), 100m, "Returned", secondLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddHours(13), 110m, "Completed");
            await InsertSaleAsync(customerId, todayUtc.AddDays(-1).AddHours(12), 1000m, "Completed", firstLocationId);
            await InsertSaleAsync(customerId, todayUtc.AddDays(1).AddHours(12), 2000m, "Completed", firstLocationId);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();

            var firstLocationTotal = await repository.GetTodayTotalAsync(firstLocationId, CancellationToken.None);
            var allLocationsTotal = await repository.GetTodayTotalAsync(locationId: null, cancellationToken: CancellationToken.None);
            var legacyAllLocationsTotal = await repository.GetTodayTotalAsync(cancellationToken: CancellationToken.None);

            Assert.Equal(60m, firstLocationTotal);
            Assert.Equal(440m, allLocationsTotal);
            Assert.Equal(allLocationsTotal, legacyAllLocationsTotal);
        }
    }
}
