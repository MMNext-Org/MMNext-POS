using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;
using Xunit.Sdk;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public class StarCashFlowReportRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public StarCashFlowReportRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task InitializeDisposableDatabaseAsync()
        {
            if (_fixture.Container is null)
            {
                throw SkipException.ForSkip("Starman cash-flow repository tests require a disposable Testcontainers MySQL database.");
            }

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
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

        private async Task<int> InsertCashFlowReportAsync(int locationId, DateTime reportDate, bool isDeleted = false)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var reportId = await connection.ExecuteScalarAsync<long>(@"
INSERT INTO StarCashFlowReports (LocationId, ReportDate, IsDeleted)
VALUES (@LocationId, @ReportDate, @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                LocationId = locationId,
                ReportDate = reportDate,
                IsDeleted = isDeleted
            });
            return checked((int)reportId);
        }

        [Fact]
        [Trait("Category", "Integration")]
        [Trait("Component", "Starman")]
        public async Task GetByLocationAndDateRangeAsync_FiltersLocationAndIncludesBothDateBoundariesInDateOrder()
        {
            await InitializeDisposableDatabaseAsync();
            var locationId = await InsertLocationAsync($"CF-LOC-{Guid.NewGuid():N}");
            var otherLocationId = await InsertLocationAsync($"CF-LOC-{Guid.NewGuid():N}");
            var fromDate = new DateTime(2026, 11, 1, 8, 0, 0);
            var toDate = new DateTime(2026, 11, 30, 18, 0, 0);

            var endBoundaryId = await InsertCashFlowReportAsync(locationId, toDate);
            await InsertCashFlowReportAsync(locationId, fromDate.AddSeconds(-1));
            var startBoundaryId = await InsertCashFlowReportAsync(locationId, fromDate);
            await InsertCashFlowReportAsync(locationId, toDate.AddSeconds(1));
            await InsertCashFlowReportAsync(otherLocationId, fromDate.AddDays(1));
            await InsertCashFlowReportAsync(locationId, fromDate.AddDays(1), isDeleted: true);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IStarCashFlowReportRepository>();

            var reports = await repository.GetByLocationAndDateRangeAsync(locationId, fromDate, toDate);
            var zeroLocationReports = await repository.GetByLocationAndDateRangeAsync(0, fromDate, toDate);

            Assert.Equal(new[] { startBoundaryId, endBoundaryId }, reports.Select(report => report.Id));
            Assert.Empty(zeroLocationReports);
        }

        [Fact]
        [Trait("Category", "Integration")]
        [Trait("Component", "Starman")]
        public async Task GetByLocationAndDateRangeAsync_CanceledTokenPropagatesCancellation()
        {
            await InitializeDisposableDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IStarCashFlowReportRepository>();
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => repository.GetByLocationAndDateRangeAsync(
                    locationId: 1,
                    fromDate: new DateTime(2026, 11, 1),
                    toDate: new DateTime(2026, 11, 30),
                    cancellationToken: cancellationSource.Token));
        }
    }
}
