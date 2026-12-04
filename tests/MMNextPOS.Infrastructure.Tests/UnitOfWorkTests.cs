using System;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// Unit-of-work behavioural tests backed by a real MySQL instance
    /// spun up via Testcontainers (no hard-coded connection strings).
    /// </summary>
    public class UnitOfWorkTests : IAsyncLifetime
    {
        private MySqlContainer _container = null!;
        private string _connectionString = null!;

        public async Task InitializeAsync()
        {
            _container = new MySqlBuilder()
                .WithDatabase("mmnextpos_test")
                .WithUsername("test")
                .WithPassword("test")
                .WithImage("mysql:8.0")
                .WithCleanUp(true)
                .Build();
            await _container.StartAsync();
            _connectionString = _container.GetConnectionString();
            // Add Allow User Variables=true to support PREPARE statements with user variables
            if (!_connectionString.Contains("Allow User Variables"))
            {
                _connectionString += ";Allow User Variables=true";
            }

            // Ensure schema exists
            var uow = new MySqlUnitOfWork(_connectionString);
            var initializer = new DatabaseInitializer(new MigrationRunner(uow, new Microsoft.Extensions.Logging.Abstractions.NullLogger<MigrationRunner>(), Microsoft.Extensions.Options.Options.Create(new ConnectionStringOptions { Default = _connectionString })),
                new Microsoft.Extensions.Logging.Abstractions.NullLogger<DatabaseInitializer>());
            await initializer.InitializeAsync();
            await uow.DisposeAsync();
        }

        public async Task DisposeAsync()
        {
            if (_container != null)
            {
                await _container.DisposeAsync();
            }
        }

        [Fact]
        public async Task CommitAsync_WhenCalledOnTransaction_CommandsSucceed()
        {
            // Arrange
            var uow = new MySqlUnitOfWork(_connectionString);
            var repo = new CustomerRepository(uow);

            await uow.BeginTransactionAsync();

            // Act – add then commit
            var cust = new Customer { Name = "UoW Test", Email = "u@example.com" };
            var added = await repo.AddAsync(cust);
            await uow.CommitAsync();

            // Cleanup
            await repo.DeleteAsync(added.Id);
            Assert.True(uow.Transaction == null); // released
        }

        [Fact]
        public async Task RollbackAsync_WhenCalledOnTransaction_DeletesAreUncommitted()
        {
            var uow = new MySqlUnitOfWork(_connectionString);
            var repo = new CustomerRepository(uow);

            await uow.BeginTransactionAsync();

            var cust = new Customer { Name = "To be rolled back", Email = "rb@example.com" };
            var added = await repo.AddAsync(cust);

            // Act – roll back
            await uow.RollbackAsync();

            var after = await repo.GetByIdAsync(added.Id);
            Assert.Null(after); // not persisted

            await uow.DisposeAsync();
        }

        [Fact]
        public async Task RollbackAsync_WhenCancelledClosesUncertainConnectionAndAllowsNextTransaction()
        {
            await using var uow = new MySqlUnitOfWork(_connectionString);
            await uow.BeginTransactionAsync();

            Assert.Equal(System.Data.ConnectionState.Open, uow.Connection.State);

            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => uow.RollbackAsync(cancellationSource.Token));

            Assert.Null(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Closed, uow.Connection.State);

            await uow.BeginTransactionAsync();

            Assert.NotNull(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Open, uow.Connection.State);
            await uow.CommitAsync();
        }

        [Fact]
        public async Task RollbackAsync_WhenCloseFails_RejectsConnectionReuse()
        {
            var closeState = System.Data.ConnectionState.Closed;
            var closeFailure = new InvalidOperationException("Simulated connection close failure.");
            await using var uow = new MySqlUnitOfWork(_connectionString, connection =>
            {
                closeState = connection.State;
                return Task.FromException(closeFailure);
            });
            var connection = uow.Connection;
            await uow.BeginTransactionAsync();

            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            var rollbackFailure = await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => uow.RollbackAsync(cancellationSource.Token));

            Assert.Equal(System.Data.ConnectionState.Open, closeState);
            Assert.Equal(System.Data.ConnectionState.Closed, connection.State);
            await Assert.ThrowsAsync<ObjectDisposedException>(() => connection.OpenAsync());
            Assert.Null(uow.Transaction);
            Assert.Same(closeFailure, rollbackFailure.Data["ConnectionCloseFailure"]);
            Assert.Throws<InvalidOperationException>(() => _ = uow.Connection);

            var beginFailure = await Assert.ThrowsAsync<InvalidOperationException>(
                () => uow.BeginTransactionAsync());
            Assert.Same(closeFailure, beginFailure.InnerException);
        }

        [Fact]
        public async Task BeginTransactionAsync_WhenCancelledAfterOpeningConnection_ClosesConnectionAndResetsRepositories()
        {
            using var cancellationSource = new CancellationTokenSource();
            await using var uow = new MySqlUnitOfWork(
                _connectionString,
                connection => connection.CloseAsync(),
                (_, cancellationToken) =>
                {
                    cancellationSource.Cancel();
                    return Task.FromCanceled<MySqlTransaction>(cancellationToken);
                });
            var repository = uow.Customers;

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => uow.BeginTransactionAsync(cancellationSource.Token));

            Assert.Null(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Closed, uow.Connection.State);
            Assert.NotSame(repository, uow.Customers);
        }

        [Fact]
        public async Task CommitAsync_WhenCancelled_CleansTransactionAndRepositoryState()
        {
            await using var uow = new MySqlUnitOfWork(_connectionString);
            var repository = uow.Customers;
            await uow.BeginTransactionAsync();
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => uow.CommitAsync(cancellationSource.Token));

            Assert.Null(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Closed, uow.Connection.State);
            Assert.NotSame(repository, uow.Customers);
        }

        [Fact]
        public async Task CommitAsync_WhenTransactionDisposalFails_CleansTransactionAndRepositoryState()
        {
            var disposeFailure = new InvalidOperationException("Simulated transaction disposal failure.");
            await using var uow = new MySqlUnitOfWork(
                _connectionString,
                connection => connection.CloseAsync(),
                disposeTransactionAsync: async transaction =>
                {
                    await transaction.DisposeAsync();
                    throw disposeFailure;
                });
            var repository = uow.Customers;
            await uow.BeginTransactionAsync();

            var actualFailure = await Assert.ThrowsAsync<InvalidOperationException>(() => uow.CommitAsync());

            Assert.Same(disposeFailure, actualFailure);
            Assert.Null(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Closed, uow.Connection.State);
            Assert.NotSame(repository, uow.Customers);
        }

        [Fact]
        public async Task RollbackAsync_WhenTransactionDisposalFailsAfterSuccessfulRollback_CleansTransactionAndRepositoryState()
        {
            var disposeFailure = new InvalidOperationException("Simulated transaction disposal failure.");
            await using var uow = new MySqlUnitOfWork(
                _connectionString,
                connection => connection.CloseAsync(),
                disposeTransactionAsync: async transaction =>
                {
                    await transaction.DisposeAsync();
                    throw disposeFailure;
                });
            var repository = uow.Customers;
            await uow.BeginTransactionAsync();
            var added = await repository.AddAsync(new Customer
            {
                Name = "Rollback disposal failure",
                Email = $"rollback-dispose-{Guid.NewGuid():N}@example.com"
            });

            var actualFailure = await Assert.ThrowsAsync<InvalidOperationException>(() => uow.RollbackAsync());

            Assert.Same(disposeFailure, actualFailure);
            Assert.Null(uow.Transaction);
            Assert.Equal(System.Data.ConnectionState.Closed, uow.Connection.State);
            Assert.NotSame(repository, uow.Customers);

            await using var verificationUow = new MySqlUnitOfWork(_connectionString);
            var rolledBackCustomer = await verificationUow.Customers.GetByIdAsync(added.Id);
            Assert.Null(rolledBackCustomer);
        }

        [Fact]
        public async Task GetByIdAsync_ExecutedOutsideTransaction_WorksWithoutException()
        {
            var uow = new MySqlUnitOfWork(_connectionString);
            var repo = new CustomerRepository(uow);

            // Act
            var list = await repo.GetAllAsync();

            // Assert – just need no failure; returning empty list is fine
            Assert.NotNull(list);
        }
    }
}
