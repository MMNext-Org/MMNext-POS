using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;
using Microsoft.Extensions.Configuration;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// MySQL implementation of IUnitOfWork using MySqlTransaction.
    /// Manages a single connection and transaction lifetime.
    /// </summary>
    public sealed class MySqlUnitOfWork : IUnitOfWork
    {
        private readonly MySqlConnection _connection;
        private readonly Func<MySqlConnection, Task> _closeConnectionAsync;
        private readonly Func<MySqlConnection, CancellationToken, Task<MySqlTransaction>> _beginTransactionAsync;
        private readonly Func<MySqlTransaction, Task> _disposeTransactionAsync;
        private MySqlTransaction? _transaction;
        private Exception? _connectionCloseFailure;
        private bool _disposed;

        // Lazy-initialized repositories
        private ISaleRepository? _sales;
        private ISaleDetailRepository? _saleDetails;
        private IPurchaseRepository? _purchases;
        private IPurchaseDetailRepository? _purchaseDetails;
        private ICustomerRepository? _customers;
        private ISupplierRepository? _suppliers;
        private IProductRepository? _products;
        private ISalesReturnRepository? _salesReturns;
        private ISalesReturnDetailRepository? _salesReturnDetails;
        private IPurchaseReturnRepository? _purchaseReturns;
        private IPurchaseReturnDetailRepository? _purchaseReturnDetails;
        private ICustomerOutstandingRepository? _customerOutstandings;
        private ISupplierOutstandingRepository? _supplierOutstandings;

        public MySqlUnitOfWork(string connectionString)
            : this(connectionString, connection => connection.CloseAsync())
        {
        }

        internal MySqlUnitOfWork(
            string connectionString,
            Func<MySqlConnection, Task> closeConnectionAsync,
            Func<MySqlConnection, CancellationToken, Task<MySqlTransaction>>? beginTransactionAsync = null,
            Func<MySqlTransaction, Task>? disposeTransactionAsync = null)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("Connection string must not be null or empty.", nameof(connectionString));
            }

            _closeConnectionAsync = closeConnectionAsync ?? throw new ArgumentNullException(nameof(closeConnectionAsync));
            _beginTransactionAsync = beginTransactionAsync ?? BeginTransactionCoreAsync;
            _disposeTransactionAsync = disposeTransactionAsync ?? (transaction => transaction.DisposeAsync().AsTask());

            // Schema migrations use MySQL user variables (e.g. SET @sql = ...) for idempotent
            // ALTER statements, which require the AllowUserVariables option to be enabled.
            var builder = new MySqlConnectionStringBuilder(connectionString);
            if (!builder.AllowUserVariables)
            {
                builder.AllowUserVariables = true;
            }

            _connection = new MySqlConnection(builder.ConnectionString);
        }

        public MySqlConnection Connection
        {
            get
            {
                EnsureConnectionUsable();
                return _connection;
            }
        }

        public MySqlTransaction? Transaction => _transaction;

        // Repository properties (lazy initialization)
        public ISaleRepository Sales => _sales ??= new SaleRepository(this);
        public ISaleDetailRepository SaleDetails => _saleDetails ??= new SaleDetailRepository(this);
        public IPurchaseRepository Purchases => _purchases ??= new PurchaseRepository(this);
        public IPurchaseDetailRepository PurchaseDetails => _purchaseDetails ??= new PurchaseDetailRepository(this);
        public ICustomerRepository Customers => _customers ??= new CustomerRepository(this);
        public ISupplierRepository Suppliers => _suppliers ??= new SupplierRepository(this);
        public IProductRepository Products => _products ??= new ProductRepository(this);
        public ISalesReturnRepository SalesReturns => _salesReturns ??= new SalesReturnRepository(this);
        public ISalesReturnDetailRepository SalesReturnDetails => _salesReturnDetails ??= new SalesReturnDetailRepository(this);
        public IPurchaseReturnRepository PurchaseReturns => _purchaseReturns ??= new PurchaseReturnRepository(this);
        public IPurchaseReturnDetailRepository PurchaseReturnDetails => _purchaseReturnDetails ??= new PurchaseReturnDetailRepository(this);
        public ICustomerOutstandingRepository CustomerOutstandings => _customerOutstandings ??= new CustomerOutstandingRepository(this);
        public ISupplierOutstandingRepository SupplierOutstandings => _supplierOutstandings ??= new SupplierOutstandingRepository(this);

        public async Task BeginTransactionAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction != null)
            {
                throw new InvalidOperationException("Transaction already started. Call CommitAsync or RollbackAsync first.");
            }

            EnsureConnectionUsable();

            try
            {
                if (_connection.State == System.Data.ConnectionState.Broken)
                {
                    await _connection.CloseAsync().ConfigureAwait(false);
                }

                if (_connection.State != System.Data.ConnectionState.Open)
                {
                    await _connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                }

                _transaction = await _beginTransactionAsync(_connection, cancellationToken).ConfigureAwait(false);
                UpdateRepositoriesTransaction();
            }
            catch (Exception beginFailure)
            {
                _transaction = null;
                UpdateRepositoriesTransaction();
                if (_connection.State != System.Data.ConnectionState.Closed)
                {
                    await CloseConnectionAfterTransactionFailureAsync(beginFailure).ConfigureAwait(false);
                }
                throw;
            }
        }

        public async Task CommitAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction == null)
            {
                throw new InvalidOperationException("No active transaction to commit.");
            }

            var transaction = _transaction;
            Exception? commitFailure = null;
            try
            {
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                commitFailure = exception;
            }
            finally
            {
                _transaction = null;
                UpdateRepositoriesTransaction();
                try
                {
                    await _disposeTransactionAsync(transaction).ConfigureAwait(false);
                }
                catch (Exception disposeFailure)
                {
                    if (commitFailure == null)
                    {
                        commitFailure = disposeFailure;
                    }
                    else
                    {
                        commitFailure.Data["TransactionDisposeFailure"] = disposeFailure;
                    }
                }

                if (commitFailure != null)
                {
                    await CloseConnectionAfterTransactionFailureAsync(commitFailure).ConfigureAwait(false);
                }
            }

            if (commitFailure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(commitFailure).Throw();
            }
        }

        public async Task RollbackAsync(CancellationToken cancellationToken = default)
        {
            if (_transaction == null)
            {
                return; // No-op if no transaction
            }

            var transaction = _transaction;
            Exception? rollbackFailure = null;
            try
            {
                await transaction.RollbackAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception)
            {
                rollbackFailure = exception;
            }
            finally
            {
                // A transport failure can leave the transaction object attached even
                // though the connection must be reopened before the next request.
                _transaction = null;
                UpdateRepositoriesTransaction();
                try
                {
                    await _disposeTransactionAsync(transaction).ConfigureAwait(false);
                }
                catch (Exception disposeFailure)
                {
                    if (rollbackFailure == null)
                    {
                        rollbackFailure = disposeFailure;
                    }
                    else
                    {
                        rollbackFailure.Data["TransactionDisposeFailure"] = disposeFailure;
                    }
                }

                if (rollbackFailure != null)
                {
                    await CloseConnectionAfterTransactionFailureAsync(rollbackFailure).ConfigureAwait(false);
                }
            }

            if (rollbackFailure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(rollbackFailure).Throw();
            }
        }

        private void EnsureConnectionUsable()
        {
            if (_connectionCloseFailure != null)
            {
                throw new InvalidOperationException(
                    "The unit of work cannot be reused because its connection could not be closed after a transaction failure.",
                    _connectionCloseFailure);
            }
        }

        private async Task CloseConnectionAfterTransactionFailureAsync(Exception transactionFailure)
        {
            try
            {
                // The server-side transaction outcome is uncertain after a transaction
                // failure. Do not let a later operation reuse this session.
                await _closeConnectionAsync(_connection).ConfigureAwait(false);
            }
            catch (Exception closeFailure)
            {
                _connectionCloseFailure = closeFailure;
                transactionFailure.Data["ConnectionCloseFailure"] = closeFailure;
                try
                {
                    await _connection.DisposeAsync().ConfigureAwait(false);
                }
                catch (Exception disposeFailure)
                {
                    transactionFailure.Data["ConnectionDisposeFailure"] = disposeFailure;
                }
            }
        }

        private static async Task<MySqlTransaction> BeginTransactionCoreAsync(
            MySqlConnection connection,
            CancellationToken cancellationToken)
        {
            return await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        }

        private void UpdateRepositoriesTransaction()
        {
            // Repositories are recreated on next access via lazy initialization
            // They will pick up the new transaction (or null) from the UoW
            _sales = null;
            _saleDetails = null;
            _purchases = null;
            _purchaseDetails = null;
            _customers = null;
            _suppliers = null;
            _products = null;
            _salesReturns = null;
            _salesReturnDetails = null;
            _purchaseReturns = null;
            _purchaseReturnDetails = null;
            _customerOutstandings = null;
            _supplierOutstandings = null;
        }

        // Specialized query methods
        public async Task<Sale?> GetSaleWithDetailsAsync(int saleId, CancellationToken cancellationToken = default)
        {
            var sale = await Sales.GetByIdAsync(saleId, cancellationToken).ConfigureAwait(false);
            if (sale == null) return null;

            var details = await SaleDetails.GetAllAsync(cancellationToken).ConfigureAwait(false);
            sale.SaleDetails = details.Where(d => d.SaleId == saleId).ToList();
            return sale;
        }

        public async Task<Purchase?> GetPurchaseWithDetailsAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            var purchase = await Purchases.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null) return null;

            var details = await PurchaseDetails.GetAllAsync(cancellationToken).ConfigureAwait(false);
            purchase.PurchaseDetails = details.Where(d => d.PurchaseId == purchaseId).ToList();
            return purchase;
        }

        public async Task<PurchaseReturn?> GetPurchaseReturnByIdAsync(int returnId, CancellationToken cancellationToken = default)
        {
            var purchaseReturn = await PurchaseReturns.GetByIdAsync(returnId, cancellationToken).ConfigureAwait(false);
            if (purchaseReturn == null) return null;

            var details = await PurchaseReturnDetails.GetAllAsync(cancellationToken).ConfigureAwait(false);
            purchaseReturn.PurchaseReturnDetails = details.Where(d => d.PurchaseReturnId == returnId).ToList();
            return purchaseReturn;
        }

        public async Task<CustomerOutstanding?> GetCustomerOutstandingByCustomerIdAsync(int customerId, CancellationToken cancellationToken = default)
        {
            var all = await CustomerOutstandings.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.FirstOrDefault(o => o.CustomerId == customerId);
        }

        public async Task<SupplierOutstanding?> GetSupplierOutstandingBySupplierIdAsync(int supplierId, CancellationToken cancellationToken = default)
        {
            var all = await SupplierOutstandings.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.FirstOrDefault(o => o.SupplierId == supplierId);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        public async ValueTask DisposeAsync()
        {
            await DisposeAsyncCore().ConfigureAwait(false);
            Dispose(false);
            GC.SuppressFinalize(this);
        }

        private void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _transaction?.Dispose();
                    _connection?.Dispose();
                }
                _disposed = true;
            }
        }

        private async ValueTask DisposeAsyncCore()
        {
            if (!_disposed)
            {
                if (_transaction != null)
                {
                    await _transaction.DisposeAsync().ConfigureAwait(false);
                }
                if (_connection != null)
                {
                    await _connection.DisposeAsync().ConfigureAwait(false);
                }
                _disposed = true;
            }
        }
    }
}
