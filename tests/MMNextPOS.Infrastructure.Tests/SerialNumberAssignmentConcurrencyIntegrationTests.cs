using System;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// Verifies serial-row and sale-detail-row locks enforce serial assignment limits under concurrency.
    /// </summary>
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class SerialNumberAssignmentConcurrencyIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SerialNumberAssignmentConcurrencyIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task AssignToSaleAsync_ConcurrentAssignmentsForSameSerial_AssignsOnlyOnce()
        {
            // This test resets the schema, so it must only run against the fixture-owned disposable container.
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var (serialNumberId, serialNumberValue, saleId, saleDetailId) = await SeedAvailableSerialAsync();

            await using var blockerConnection = new MySqlConnection(_fixture.ConnectionString);
            await blockerConnection.OpenAsync();
            await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
            await blockerConnection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT Id FROM SerialNumbers WHERE Id = @SerialNumberId FOR UPDATE",
                new { SerialNumberId = serialNumberId },
                transaction: blockerTransaction));

            Task<InvalidOperationException?> AssignAsync() => Task.Run(async () =>
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var serialNumberService = scope.ServiceProvider.GetRequiredService<ISerialNumberService>();
                try
                {
                    await serialNumberService.AssignToSaleAsync(
                        serialNumberValue,
                        saleId,
                        saleDetailId,
                        userId: 1);
                    return null;
                }
                catch (InvalidOperationException exception)
                {
                    return exception;
                }
            });

            var firstAssignment = AssignAsync();
            var secondAssignment = AssignAsync();
            bool bothAssignmentsWaitedOnSerialRow;
            try
            {
                bothAssignmentsWaitedOnSerialRow = await WaitForSerialLockWaitersAsync(2, TimeSpan.FromSeconds(10));
            }
            finally
            {
                // Release the deliberately held row even if polling or assertions fail.
                await blockerTransaction.CommitAsync();
            }

            var outcomes = await Task.WhenAll(firstAssignment, secondAssignment);

            Assert.True(
                bothAssignmentsWaitedOnSerialRow,
                "Both assignments should wait on the same serial row before the blocking transaction is released.");
            Assert.Single(outcomes, outcome => outcome == null);
            Assert.Single(outcomes, outcome => outcome?.Message.Contains("is not available for sale", StringComparison.Ordinal) == true);
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var serialRepository = scope.ServiceProvider.GetRequiredService<ISerialNumberRepository>();
                var persistedSerial = await serialRepository.GetBySerialNumberAsync(serialNumberValue);
                Assert.NotNull(persistedSerial);
                Assert.Equal(SerialStatus.Sold, persistedSerial.Status);
            }
            Assert.Equal(1, await ScalarAsync<int>(
                "SELECT COUNT(*) FROM SerialTrackings WHERE SerialNumberId = @SerialNumberId AND MovementType IN ('Sold', '1')",
                new { SerialNumberId = serialNumberId }));
            Assert.Equal(1, await ScalarAsync<int>(@"
SELECT COUNT(*)
FROM SerialTrackings
WHERE SerialNumberId = @SerialNumberId
  AND MovementType IN ('Sold', '1')
  AND SaleDetailId = @SaleDetailId
  AND ReferenceId = @SaleId
  AND ReferenceType = 'Sale'",
                new { SerialNumberId = serialNumberId, SaleDetailId = saleDetailId, SaleId = saleId }));
        }

        [Fact]
        public async Task AssignToSaleAsync_AssignmentsAtSaleDetailQuantityLimit_RejectsOverflow()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var scenario = await SeedAvailableSerialsAsync(detailQuantity: 2, serialCount: 3);
            using var scope = _fixture.ServiceProvider.CreateScope();
            var serialNumberService = scope.ServiceProvider.GetRequiredService<ISerialNumberService>();

            await serialNumberService.AssignToSaleAsync(scenario.Serials[0].SerialNumberValue, scenario.SaleId, scenario.SaleDetailId, userId: 1);
            await serialNumberService.AssignToSaleAsync(scenario.Serials[1].SerialNumberValue, scenario.SaleId, scenario.SaleDetailId, userId: 1);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => serialNumberService.AssignToSaleAsync(
                scenario.Serials[2].SerialNumberValue,
                scenario.SaleId,
                scenario.SaleDetailId,
                userId: 1));

            Assert.Contains("has reached its serial assignment limit of 2", exception.Message);
            Assert.Equal(2, await ScalarAsync<int>(@"
SELECT COUNT(*)
FROM SerialTrackings
WHERE SaleDetailId = @SaleDetailId
  AND ReferenceId = @SaleId
  AND ReferenceType = 'Sale'
  AND MovementType IN ('Sold', '1')
  AND IsDeleted = 0",
                new { SaleDetailId = scenario.SaleDetailId, SaleId = scenario.SaleId }));
        }

        [Fact]
        public async Task AssignToSaleAsync_ReturnedSerialCanBeResoldWithoutConsumingOldAssignment()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var scenario = await SeedAvailableSerialsAsync(detailQuantity: 1, serialCount: 2);
            using var scope = _fixture.ServiceProvider.CreateScope();
            var serialNumberService = scope.ServiceProvider.GetRequiredService<ISerialNumberService>();
            var serial = scenario.Serials[0];

            await serialNumberService.AssignToSaleAsync(serial.SerialNumberValue, scenario.SaleId, scenario.SaleDetailId, userId: 1);
            await serialNumberService.ReturnAsync(serial.SerialNumberValue, returnId: 1, userId: 1, reason: "Regression test return");
            var trackingRepository = scope.ServiceProvider.GetRequiredService<ISerialTrackingRepository>();
            Assert.Equal(0, await trackingRepository.CountCurrentSaleAssignmentsAsync(scenario.SaleId, scenario.SaleDetailId));

            await serialNumberService.AssignToSaleAsync(serial.SerialNumberValue, scenario.SaleId, scenario.SaleDetailId, userId: 1);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => serialNumberService.AssignToSaleAsync(
                scenario.Serials[1].SerialNumberValue,
                scenario.SaleId,
                scenario.SaleDetailId,
                userId: 1));

            Assert.Contains("has reached its serial assignment limit of 1", exception.Message);
            Assert.Equal(1, await trackingRepository.CountCurrentSaleAssignmentsAsync(scenario.SaleId, scenario.SaleDetailId));
            Assert.Equal(2, await ScalarAsync<int>(@"
SELECT COUNT(*)
FROM SerialTrackings
WHERE SerialNumberId = @SerialNumberId
  AND SaleDetailId = @SaleDetailId
  AND MovementType IN ('Sold', '1')
  AND IsDeleted = 0",
                new { SerialNumberId = serial.SerialNumberId, SaleDetailId = scenario.SaleDetailId }));
        }

        [Fact]
        public async Task AssignToSaleAsync_ConcurrentDifferentSerialsForSameDetail_RespectQuantityLimit()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var scenario = await SeedAvailableSerialsAsync(detailQuantity: 1, serialCount: 2);
            await using var blockerConnection = new MySqlConnection(_fixture.ConnectionString);
            await blockerConnection.OpenAsync();
            await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
            await blockerConnection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT Id FROM SaleDetails WHERE Id = @SaleDetailId FOR UPDATE",
                new { scenario.SaleDetailId },
                transaction: blockerTransaction));

            Task<InvalidOperationException?> AssignAsync(string serialNumberValue) => Task.Run(async () =>
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var serialNumberService = scope.ServiceProvider.GetRequiredService<ISerialNumberService>();
                try
                {
                    await serialNumberService.AssignToSaleAsync(
                        serialNumberValue,
                        scenario.SaleId,
                        scenario.SaleDetailId,
                        userId: 1);
                    return null;
                }
                catch (InvalidOperationException exception)
                {
                    return exception;
                }
            });

            var firstAssignment = AssignAsync(scenario.Serials[0].SerialNumberValue);
            var secondAssignment = AssignAsync(scenario.Serials[1].SerialNumberValue);
            bool bothAssignmentsWaitedOnSaleDetail;
            try
            {
                bothAssignmentsWaitedOnSaleDetail = await WaitForSaleDetailLockWaitersAsync(2, TimeSpan.FromSeconds(10));
            }
            finally
            {
                await blockerTransaction.CommitAsync();
            }

            var outcomes = await Task.WhenAll(firstAssignment, secondAssignment);

            Assert.True(
                bothAssignmentsWaitedOnSaleDetail,
                "Both assignments should serialize on the same sale-detail row before the blocking transaction is released.");
            Assert.Single(outcomes, outcome => outcome == null);
            Assert.Single(outcomes, outcome => outcome?.Message.Contains("has reached its serial assignment limit", StringComparison.Ordinal) == true);
            using var verificationScope = _fixture.ServiceProvider.CreateScope();
            var trackingRepository = verificationScope.ServiceProvider.GetRequiredService<ISerialTrackingRepository>();
            Assert.Equal(1, await trackingRepository.CountCurrentSaleAssignmentsAsync(scenario.SaleId, scenario.SaleDetailId));
        }

        private async Task<(int SerialNumberId, string SerialNumberValue, int SaleId, int SaleDetailId)> SeedAvailableSerialAsync()
        {
            var scenario = await SeedAvailableSerialsAsync(detailQuantity: 1, serialCount: 1);
            var serial = scenario.Serials[0];
            return (serial.SerialNumberId, serial.SerialNumberValue, scenario.SaleId, scenario.SaleDetailId);
        }

        private async Task<(int SaleId, int SaleDetailId, (int SerialNumberId, string SerialNumberValue)[] Serials)> SeedAvailableSerialsAsync(
            int detailQuantity,
            int serialCount)
        {
            var suffix = Guid.NewGuid().ToString("N")[..8];
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();

            var locationId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Locations (Code, Name, IsActive, IsDeleted)
VALUES (@Code, 'Serial Assignment Race Location', 1, 0);
SELECT LAST_INSERT_ID();", new { Code = $"SN-RACE-LOC-{suffix}" });
            var productId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Serial Assignment Race Product', 10.00, @SerialCount, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"SN-RACE-{suffix}", SerialCount = serialCount });
            var customerId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Customers (Code, Name, IsActive, IsDeleted)
VALUES (@Code, 'Serial Assignment Race Customer', 1, 0);
SELECT LAST_INSERT_ID();", new { Code = $"SN-RACE-CUST-{suffix}" });
            var saleId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, Status, IsDeleted)
VALUES (@CustomerId, UTC_TIMESTAMP(), @TotalAmount, 'Completed', 0);
SELECT LAST_INSERT_ID();", new { CustomerId = customerId, TotalAmount = detailQuantity * 10m });
            var saleDetailId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO SaleDetails (SaleId, ProductId, Quantity, UnitPrice, IsDeleted)
VALUES (@SaleId, @ProductId, @Quantity, 10.00, 0);
SELECT LAST_INSERT_ID();", new { SaleId = saleId, ProductId = productId, Quantity = detailQuantity });
            var serials = new (int SerialNumberId, string SerialNumberValue)[serialCount];
            for (var index = 0; index < serialCount; index++)
            {
                var serialNumberValue = $"SN-RACE-{suffix}-{index + 1:D2}";
                var serialNumberId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO SerialNumbers (SerialNumberValue, ProductId, LocationId, Status, IsActive, IsDeleted)
VALUES (@SerialNumberValue, @ProductId, @LocationId, 'Available', 1, 0);
SELECT LAST_INSERT_ID();", new { SerialNumberValue = serialNumberValue, ProductId = productId, LocationId = locationId });
                serials[index] = (serialNumberId, serialNumberValue);
            }

            return (saleId, saleDetailId, serials);
        }

        private async Task<int> ScalarAsync(string sql, object parameters)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.ExecuteScalarAsync<int>(sql, parameters);
        }

        private async Task<T> ScalarAsync<T>(string sql, object parameters)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var result = await connection.ExecuteScalarAsync<T?>(sql, parameters);
            if (result is null)
                throw new InvalidOperationException("The scalar query returned NULL.");
            return result;
        }

        private async Task<bool> WaitForSerialLockWaitersAsync(int expectedWaiters, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var waiters = await ScalarAsync(@"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'SerialNumbers'
  AND LOCK_TYPE = 'RECORD'
  AND LOCK_STATUS = 'WAITING';", new { });
                if (waiters >= expectedWaiters)
                    return true;

                await Task.Delay(25);
            }

            return false;
        }

        private async Task<bool> WaitForSaleDetailLockWaitersAsync(int expectedWaiters, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var waiters = await ScalarAsync(@"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'SaleDetails'
  AND LOCK_TYPE = 'RECORD'
  AND LOCK_STATUS = 'WAITING';", new { });
                if (waiters >= expectedWaiters)
                    return true;

                await Task.Delay(25);
            }

            return false;
        }
    }
}
