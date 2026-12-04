using System;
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
    public sealed class OutstandingRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public OutstandingRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetByOwnerIdAsync_ReturnsAllActiveRowsOnlyForRequestedOwner()
        {
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            var suffix = Guid.NewGuid().ToString("N");
            int customerId;
            int otherCustomerId;
            int supplierId;
            int otherSupplierId;
            int firstCustomerRowId;
            int secondCustomerRowId;
            int firstSupplierRowId;
            int secondSupplierRowId;

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await using var transaction = await connection.BeginTransactionAsync();

                customerId = await InsertCustomerAsync(connection, transaction, $"C{suffix[..12]}A", "Outstanding Customer A");
                otherCustomerId = await InsertCustomerAsync(connection, transaction, $"C{suffix[..12]}B", "Outstanding Customer B");
                supplierId = await InsertSupplierAsync(connection, transaction, $"S-{suffix[..12]}-A", "Outstanding Supplier A");
                otherSupplierId = await InsertSupplierAsync(connection, transaction, $"S-{suffix[..12]}-B", "Outstanding Supplier B");

                var firstDate = new DateTime(2026, 11, 10);
                var secondDate = new DateTime(2026, 11, 12);
                var deletedDate = new DateTime(2026, 11, 15);
                firstCustomerRowId = await InsertCustomerOutstandingAsync(connection, transaction, customerId, firstDate, 100m, 25m, 75m, isDeleted: false);
                secondCustomerRowId = await InsertCustomerOutstandingAsync(connection, transaction, customerId, secondDate, 50m, 10m, 40m, isDeleted: false);
                _ = await InsertCustomerOutstandingAsync(connection, transaction, customerId, deletedDate, 5m, 0m, 5m, isDeleted: true);
                _ = await InsertCustomerOutstandingAsync(connection, transaction, otherCustomerId, firstDate, 700m, 0m, 700m, isDeleted: false);

                firstSupplierRowId = await InsertSupplierOutstandingAsync(connection, transaction, supplierId, firstDate, 20m, 100m, 80m, isDeleted: false);
                secondSupplierRowId = await InsertSupplierOutstandingAsync(connection, transaction, supplierId, secondDate, 10m, 50m, 40m, isDeleted: false);
                _ = await InsertSupplierOutstandingAsync(connection, transaction, supplierId, deletedDate, 5m, 0m, 5m, isDeleted: true);
                _ = await InsertSupplierOutstandingAsync(connection, transaction, otherSupplierId, firstDate, 0m, 900m, 900m, isDeleted: false);

                await transaction.CommitAsync();
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var customerRepository = scope.ServiceProvider.GetRequiredService<ICustomerOutstandingRepository>();
            var supplierRepository = scope.ServiceProvider.GetRequiredService<ISupplierOutstandingRepository>();

            var customerRows = await customerRepository.GetByCustomerIdAsync(customerId);
            var supplierRows = await supplierRepository.GetBySupplierIdAsync(supplierId);

            Assert.Equal(new[] { firstCustomerRowId, secondCustomerRowId }, customerRows.Select(row => row.Id));
            Assert.All(customerRows, row => Assert.Equal(customerId, row.CustomerId));
            Assert.Equal(new[] { firstSupplierRowId, secondSupplierRowId }, supplierRows.Select(row => row.Id));
            Assert.All(supplierRows, row => Assert.Equal(supplierId, row.SupplierId));
        }

        private static Task<int> InsertCustomerAsync(MySqlConnection connection, MySqlTransaction transaction, string code, string name)
        {
            return connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name)
VALUES (@Code, @Name);
SELECT LAST_INSERT_ID();", new { Code = code, Name = name }, transaction);
        }

        private static Task<int> InsertSupplierAsync(MySqlConnection connection, MySqlTransaction transaction, string code, string name)
        {
            return connection.ExecuteScalarAsync<int>(@"
INSERT INTO Suppliers (Code, Name)
VALUES (@Code, @Name);
SELECT LAST_INSERT_ID();", new { Code = code, Name = name }, transaction);
        }

        private static Task<int> InsertCustomerOutstandingAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int customerId,
            DateTime transactionDate,
            decimal debitAmount,
            decimal creditAmount,
            decimal balance,
            bool isDeleted)
        {
            return connection.ExecuteScalarAsync<int>(@"
INSERT INTO CustomerOutstandings (CustomerId, TransactionDate, DebitAmount, CreditAmount, Balance, Status, IsDeleted)
VALUES (@CustomerId, @TransactionDate, @DebitAmount, @CreditAmount, @Balance, 'Open', @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                CustomerId = customerId,
                TransactionDate = transactionDate,
                DebitAmount = debitAmount,
                CreditAmount = creditAmount,
                Balance = balance,
                IsDeleted = isDeleted
            }, transaction);
        }

        private static Task<int> InsertSupplierOutstandingAsync(
            MySqlConnection connection,
            MySqlTransaction transaction,
            int supplierId,
            DateTime transactionDate,
            decimal debitAmount,
            decimal creditAmount,
            decimal balance,
            bool isDeleted)
        {
            return connection.ExecuteScalarAsync<int>(@"
INSERT INTO SupplierOutstandings (SupplierId, TransactionDate, DebitAmount, CreditAmount, Balance, Status, IsDeleted)
VALUES (@SupplierId, @TransactionDate, @DebitAmount, @CreditAmount, @Balance, 'Open', @IsDeleted);
SELECT LAST_INSERT_ID();", new
            {
                SupplierId = supplierId,
                TransactionDate = transactionDate,
                DebitAmount = debitAmount,
                CreditAmount = creditAmount,
                Balance = balance,
                IsDeleted = isDeleted
            }, transaction);
        }
    }
}
