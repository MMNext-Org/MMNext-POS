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
    /// Verifies that repeated concurrent submissions of one pending payment cannot
    /// apply the same receipt to MySQL invoice and receivable balances more than once.
    /// </summary>
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class PaymentServiceIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public PaymentServiceIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task ProcessPaymentAsync_ConcurrentDuplicatePost_AppliesPendingPaymentExactlyOnce()
        {
            // ResetDatabaseAsync drops every table; require the fixture-owned disposable
            // container before any database operation so this test can never reset an
            // externally configured database.
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedCustomerAndProductAsync();

            Sale sale;
            using (var saleScope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = saleScope.ServiceProvider.GetRequiredService<ISalesService>();
                sale = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc) },
                    new[] { new SaleDetail { ProductId = productId, Quantity = 10, UnitPrice = 10m } },
                    new SalePaymentRequest { AmountTendered = 0m, Method = "Cash" });
            }

            Payment pendingPayment;
            using (var paymentScope = _fixture.ServiceProvider.CreateScope())
            {
                var paymentService = paymentScope.ServiceProvider.GetRequiredService<IPaymentService>();
                var repository = paymentScope.ServiceProvider.GetRequiredService<IPaymentRepository>();
                var created = await paymentService.AddAsync(new Payment
                {
                    PaymentNo = "PAY-DUPLICATE-POST",
                    PaymentType = "Customer",
                    CustomerId = customerId,
                    SaleId = sale.Id,
                    Amount = 40m,
                    Method = "Cash",
                    PaymentDate = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
                    Status = "Pending"
                });

                pendingPayment = await repository.GetByIdAsync(created.Id)
                    ?? throw new InvalidOperationException("The seeded pending payment could not be reloaded.");
            }

            Assert.Equal("Pending", pendingPayment.Status);
            Assert.Equal(100m, await ScalarAsync<decimal>(
                "SELECT AmountDue FROM Invoices WHERE SaleId = @SaleId",
                new { SaleId = sale.Id }));
            Assert.Equal(100m, await ScalarAsync<decimal>(
                "SELECT Balance FROM CustomerOutstandings WHERE SaleId = @SaleId",
                new { SaleId = sale.Id }));

            await using var blockerConnection = new MySqlConnection(_fixture.ConnectionString);
            await blockerConnection.OpenAsync();
            await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
            await blockerConnection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT Id FROM Sales WHERE Id = @SaleId FOR UPDATE",
                new { SaleId = sale.Id },
                transaction: blockerTransaction));

            Task<ValidationException?> SubmitDuplicatePostAsync() => Task.Run(async () =>
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                try
                {
                    await paymentService.ProcessPaymentAsync(new Payment
                    {
                        Id = pendingPayment.Id,
                        PaymentNo = pendingPayment.PaymentNo,
                        PaymentType = pendingPayment.PaymentType,
                        CustomerId = pendingPayment.CustomerId,
                        SaleId = pendingPayment.SaleId,
                        Amount = pendingPayment.Amount,
                        Method = pendingPayment.Method,
                        PaymentDate = pendingPayment.PaymentDate,
                        Status = "Cleared",
                        UpdatedAt = pendingPayment.UpdatedAt
                    });
                    return null;
                }
                catch (ValidationException exception)
                {
                    return exception;
                }
            });

            var firstAttempt = SubmitDuplicatePostAsync();
            var secondAttempt = SubmitDuplicatePostAsync();
            bool bothReachedSaleLock;
            try
            {
                bothReachedSaleLock = await WaitForSaleLockWaitersAsync(2, TimeSpan.FromSeconds(10));
            }
            finally
            {
                // Never leave the test row locked, including on assertion or query failure.
                await blockerTransaction.CommitAsync();
            }

            var outcomes = await Task.WhenAll(firstAttempt, secondAttempt);

            Assert.True(bothReachedSaleLock, "Both duplicate posts should wait on the same sale lock before either is released.");
            Assert.Single(outcomes, outcome => outcome == null);
            Assert.Single(outcomes, outcome => outcome != null);

            var persistedPayment = await QuerySingleAsync<(decimal Amount, string Status)>(
                "SELECT Amount, Status FROM Payments WHERE Id = @PaymentId AND IsDeleted = 0",
                new { PaymentId = pendingPayment.Id });
            Assert.Equal((40m, "Cleared"), persistedPayment);
            Assert.Equal(60m, await ScalarAsync<decimal>(
                "SELECT AmountDue FROM Invoices WHERE SaleId = @SaleId AND IsDeleted = 0",
                new { SaleId = sale.Id }));
            Assert.Equal(60m, await ScalarAsync<decimal>(
                "SELECT Balance FROM CustomerOutstandings WHERE SaleId = @SaleId AND IsDeleted = 0",
                new { SaleId = sale.Id }));
            Assert.Equal(40m, await ScalarAsync<decimal>(
                "SELECT CreditAmount FROM CustomerOutstandings WHERE SaleId = @SaleId AND IsDeleted = 0",
                new { SaleId = sale.Id }));
        }

        private async Task<(int ProductId, int CustomerId)> SeedCustomerAndProductAsync()
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();

            var customerId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES ('PAY-RACE-CUSTOMER', 'Payment Race Customer', '1 Test St', '555-0001', 'pay-race@test.local', 1, 0);
SELECT LAST_INSERT_ID();");
            var productId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES ('PAY-RACE-PRODUCT', 'Payment Race Product', 10.00, 100, 1, 0);
SELECT LAST_INSERT_ID();");

            return (productId, customerId);
        }

        private async Task<T> ScalarAsync<T>(string sql, object parameters)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            var result = await connection.ExecuteScalarAsync<T>(sql, parameters);
            if (result is null)
                throw new InvalidOperationException("The scalar query returned NULL.");
            return result;
        }

        private async Task<T> QuerySingleAsync<T>(string sql, object parameters)
        {
            await using var connection = new MySqlConnection(_fixture.ConnectionString);
            await connection.OpenAsync();
            return await connection.QuerySingleAsync<T>(sql, parameters);
        }

        private async Task<bool> WaitForSaleLockWaitersAsync(int expectedWaiters, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var waiters = await ScalarAsync<int>(@"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'Sales'
  AND LOCK_TYPE = 'RECORD'
  AND INDEX_NAME = 'PRIMARY'
  AND LOCK_STATUS = 'WAITING';", new { });
                if (waiters >= expectedWaiters)
                    return true;

                await Task.Delay(25);
            }

            return false;
        }
    }
}
