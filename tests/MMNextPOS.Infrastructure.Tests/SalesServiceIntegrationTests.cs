using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using MMNextPOS.Application;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;
using Xunit.Sdk;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// End-to-end integration tests for <see cref="SalesService.CreateSaleAsync"/> against a
    /// real MySQL testcontainer. These tests close the R3 (schema/migration) and R4
    /// (transaction rollback) risk-register evidence gaps by asserting what the
    /// Phase 2 service-layer changes actually do in MySQL — atomic stock decrement,
    /// stock-movement audit row, auto-generated invoice number, consistent
    /// invoice/payment/outstanding settlement, audit log inside the transaction, and rollback on failure.
    /// </summary>
    [Collection(nameof(MySqlContainerCollection))]
    public class SalesServiceIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public SalesServiceIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task<(int productId, int customerId)> SeedProductAndCustomerAsync(
            int initialStock, decimal price, string sku = "TEST-SKU", string customerCode = "TEST-CUST")
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            // Seed a customer (no FK dependencies required for a customer).
            const string insertCustomer = @"
INSERT INTO Customers (Code, Name, Address, Phone, Email, IsActive, IsDeleted)
VALUES (@Code, @Name, '1 Test St', '555-0001', 'cust@test.local', 1, 0);
SELECT LAST_INSERT_ID();";
            var customerId = (int)await conn.ExecuteScalarAsync<long>(
                insertCustomer, new { Code = customerCode, Name = "Test Customer" });

            // Seed a product. The Sales table doesn't FK to Products, so we can skip Category.
            const string insertProduct = @"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, @Name, @Price, @Stock, 1, 0);
SELECT LAST_INSERT_ID();";
            var productId = (int)await conn.ExecuteScalarAsync<long>(
                insertProduct, new { Sku = sku, Name = "Test Product", Price = price, Stock = initialStock });

            return (productId, customerId);
        }

        private async Task<T?> ScalarAsync<T>(string sql, object? parameters = null)
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();
            return await conn.ExecuteScalarAsync<T?>(sql, parameters);
        }

        private async Task<int> CountAsync(string sql, object? parameters = null)
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();
            return await conn.ExecuteScalarAsync<int>(sql, parameters);
        }

        private async Task<IReadOnlyList<T>> QueryAsync<T>(string sql, object? parameters = null)
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();
            var rows = await conn.QueryAsync<T>(sql, parameters);
            return rows.ToList();
        }

        private static Sale CreateRequestSale(string requestKey, int customerId, DateTime saleDate) => new()
        {
            RequestKey = requestKey,
            CustomerId = customerId,
            CustomerName = "Test Customer",
            SaleDate = saleDate,
            Status = "Completed"
        };

        private static List<SaleDetail> CreateRequestDetails(int productId, int quantity, decimal unitPrice) => new()
        {
            new SaleDetail
            {
                ProductId = productId,
                Quantity = quantity,
                UnitPrice = unitPrice,
                Product = new Product { Id = productId, Name = "Test Product" }
            }
        };

        private async Task<bool> WaitForSaleRowLockWaitersAsync(int expectedWaiters, TimeSpan timeout)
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
  AND LOCK_STATUS = 'WAITING'");
                if (waiters >= expectedWaiters)
                    return true;

                await Task.Delay(25);
            }

            return false;
        }

        [Fact]
        public async Task CreateSaleAsync_HappyPath_WritesAllSideEffects()
        {
            // Arrange — fresh DB, seeded product with 100 units and a customer
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 100, price: 10.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 30m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 3, UnitPrice = 10.00m }
            };

            // Act
            var created = await salesService.CreateSaleAsync(sale, details);

            // Assert — sale row
            Assert.NotEqual(0, created.Id);
            var salesRows = await CountAsync("SELECT COUNT(*) FROM Sales WHERE Id = @Id", new { created.Id });
            Assert.Equal(1, salesRows);

            // Assert — sale details
            var saleDetailCount = await CountAsync(
                "SELECT COUNT(*) FROM SaleDetails WHERE SaleId = @Id", new { created.Id });
            Assert.Equal(1, saleDetailCount);

            // Assert — products.StockQuantity decremented (100 - 3 = 97)
            var newStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(97, newStock);

            // Assert — stock movement header (MovementType = 'Sale')
            // MySQL 8.0 forbids LIMIT inside an IN subquery, so look up the movement id
            // by joining on StockMovementDetails.
            var movementType = await ScalarAsync<string?>(@"
SELECT sm.MovementType
FROM StockMovements sm
INNER JOIN StockMovementDetails smd ON smd.StockMovementId = sm.Id
WHERE smd.ProductId = @Id
LIMIT 1", new { Id = productId });
            Assert.Equal("Sale", movementType);

            // Assert — exactly one StockMovementDetails row for this sale/product, quantity = 3
            var movementDetails = await QueryAsync<(int ProductId, int Quantity)>(
                "SELECT ProductId, Quantity FROM StockMovementDetails WHERE ProductId = @Id",
                new { Id = productId });
            Assert.Single(movementDetails);
            Assert.Equal((productId, 3), movementDetails[0]);

            // Assert — invoice auto-generated with INV-YYYY-NNNNNN format
            var invoice = await QueryAsync<(string InvoiceNo, int SaleId, int CustomerId, decimal AmountDue, string Status)>(
                "SELECT InvoiceNo, SaleId, CustomerId, AmountDue, Status FROM Invoices WHERE SaleId = @Id",
                new { created.Id });
            Assert.Single(invoice);
            var (invoiceNo, saleId, custId, amountDue, status) = invoice[0];
            Assert.Equal(created.Id, saleId);
            Assert.Equal(customerId, custId);
            Assert.Equal(0m, amountDue);
            Assert.Equal("Paid", status);
            Assert.StartsWith($"INV-{DateTime.UtcNow.Year}-", invoiceNo);
            Assert.Equal("000001", invoiceNo.Substring(invoiceNo.Length - 6));

            // Assert — InvoiceSequences row exists and LastValue = 1
            var seqLast = await ScalarAsync<long>(
                "SELECT LastValue FROM InvoiceSequences WHERE Year = @Year AND Prefix = 'INV'",
                new { Year = DateTime.UtcNow.Year });
            Assert.Equal(1L, seqLast);

            // A fully paid sale must not also create a receivable.
            var outstandingCount = await CountAsync(
                "SELECT COUNT(*) FROM CustomerOutstandings WHERE SaleId = @Id", new { created.Id });
            Assert.Equal(0, outstandingCount);
            var payment = await QueryAsync<(decimal Amount, string Method, string Status)>(
                "SELECT Amount, Method, Status FROM Payments WHERE SaleId = @Id", new { created.Id });
            Assert.Equal((30m, "Cash", "Cleared"), Assert.Single(payment));

            // Assert — sale audit row in ChangeDateLogs, written BEFORE commit
            var saleAudit = await QueryAsync<(string EntityName, int EntityId, string Action)>(
                "SELECT EntityName, EntityId, Action FROM ChangeDateLogs WHERE EntityName = 'Sale' AND EntityId = @Id",
                new { created.Id });
            Assert.Single(saleAudit);
            Assert.Equal(("Sale", created.Id, "Create"), saleAudit[0]);
        }

        [Fact]
        public async Task CreateSaleAsync_ReservesAscendingProductIdsBeforeBlockingOnHigherId()
        {
            if (_fixture.Container is null)
                throw SkipException.ForSkip("Sale lock-order concurrency tests require a disposable Testcontainers MySQL database.");

            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (lowerProductId, customerId) = await SeedProductAndCustomerAsync(
                initialStock: 20, price: 5m, sku: "LOCK-ORDER-LOW", customerCode: "LOCK-ORDER-CUSTOMER");
            int higherProductId;
            await using (var seedConnection = new MySqlConnection(_fixture.ConnectionString))
            {
                await seedConnection.OpenAsync();
                higherProductId = (int)await seedConnection.ExecuteScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES ('LOCK-ORDER-HIGH', 'Higher Lock-Order Product', 5.00, 20, 1, 0);
SELECT LAST_INSERT_ID();");
            }

            Assert.True(lowerProductId < higherProductId);

            await using var blockerConnection = new MySqlConnection(_fixture.ConnectionString);
            await blockerConnection.OpenAsync();
            await using var blockerTransaction = await blockerConnection.BeginTransactionAsync();
            var lockedProductId = await blockerConnection.QuerySingleAsync<int>(
                "SELECT Id FROM Products WHERE Id = @Id FOR UPDATE",
                new { Id = higherProductId },
                transaction: blockerTransaction);
            Assert.Equal(higherProductId, lockedProductId);

            Task<Sale> saleTask = Task.Run(async () =>
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                return await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail>
                    {
                        new SaleDetail { ProductId = higherProductId, Quantity = 1, UnitPrice = 5m },
                        new SaleDetail { ProductId = lowerProductId, Quantity = 1, UnitPrice = 5m }
                    });
            });

            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
            var observedAscendingLockOrder = false;
            try
            {
                while (DateTime.UtcNow < deadline)
                {
                    var matchingWaits = await ScalarAsync<int>(@"
SELECT COUNT(*)
FROM performance_schema.data_locks AS waiting
WHERE waiting.OBJECT_SCHEMA = DATABASE()
  AND waiting.OBJECT_NAME = 'Products'
  AND waiting.INDEX_NAME = 'PRIMARY'
  AND waiting.LOCK_TYPE = 'RECORD'
  AND waiting.LOCK_STATUS = 'WAITING'
  AND waiting.LOCK_DATA = CAST(@HigherProductId AS CHAR)
  AND EXISTS (
      SELECT 1
      FROM performance_schema.data_locks AS acquired
      WHERE acquired.THREAD_ID = waiting.THREAD_ID
        AND acquired.OBJECT_SCHEMA = DATABASE()
        AND acquired.OBJECT_NAME = 'Products'
        AND acquired.INDEX_NAME = 'PRIMARY'
        AND acquired.LOCK_TYPE = 'RECORD'
        AND acquired.LOCK_STATUS = 'GRANTED'
        AND acquired.LOCK_DATA = CAST(@LowerProductId AS CHAR))",
                        new { HigherProductId = higherProductId, LowerProductId = lowerProductId });
                    if (matchingWaits > 0)
                    {
                        observedAscendingLockOrder = true;
                        break;
                    }

                    await Task.Delay(25);
                }
            }
            finally
            {
                await blockerTransaction.RollbackAsync();
            }

            var created = await saleTask.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.True(observedAscendingLockOrder,
                "While waiting for the higher product ID, the sale transaction should already hold the lower product ID row lock.");

            var persistedProductOrder = await QueryAsync<int>(
                "SELECT ProductId FROM SaleDetails WHERE SaleId = @SaleId ORDER BY Id",
                new { SaleId = created.Id });
            Assert.Equal(new[] { higherProductId, lowerProductId }, persistedProductOrder);
            Assert.Equal(19, await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = lowerProductId }));
            Assert.Equal(19, await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = higherProductId }));
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_RepeatedRequest_ReplaysOriginalSaleAndReceiptWithoutSideEffects()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 8, price: 10.00m);
            var requestKey = Guid.NewGuid().ToString("N");
            var saleDate = new DateTime(2026, 11, 28, 4, 30, 0, DateTimeKind.Utc);
            SaleCreationResult original;

            using (var firstScope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = firstScope.ServiceProvider.GetRequiredService<ISalesService>();
                original = await salesService.CreateSaleWithReceiptAsync(
                    CreateRequestSale(requestKey, customerId, saleDate),
                    CreateRequestDetails(productId, quantity: 2, unitPrice: 10m),
                    new SalePaymentRequest { AmountTendered = 20m, Method = "Cash" });
            }

            using (var retryScope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = retryScope.ServiceProvider.GetRequiredService<ISalesService>();
                var replay = await salesService.CreateSaleWithReceiptAsync(
                    CreateRequestSale(requestKey, customerId, saleDate),
                    CreateRequestDetails(productId, quantity: 2, unitPrice: 10m),
                    new SalePaymentRequest { AmountTendered = 20m, Method = "Cash" });

                Assert.Equal(original.Sale.Id, replay.Sale.Id);
                Assert.Equal(original.Sale.InvoiceNo, replay.Sale.InvoiceNo);
                Assert.Equal(original.Sale.RequestHash, replay.Sale.RequestHash);
                Assert.Equal(original.ReceiptText, replay.ReceiptText);
                Assert.Contains("Test Product", replay.ReceiptText, StringComparison.Ordinal);
                Assert.Equal(64, replay.Sale.RequestHash?.Length);
            }

            Assert.Equal(6, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Sales"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM SaleDetails"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM StockMovementDetails"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Invoices"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Payments"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Sale' AND Action = 'Create'"));
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_ReusedRequestKeyWithDifferentContents_IsRejectedWithoutExtraWrites()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 10.00m);
            var requestKey = Guid.NewGuid().ToString("N");
            var saleDate = new DateTime(2026, 11, 28, 4, 30, 0, DateTimeKind.Utc);

            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                await salesService.CreateSaleWithReceiptAsync(
                    CreateRequestSale(requestKey, customerId, saleDate),
                    CreateRequestDetails(productId, quantity: 1, unitPrice: 10m),
                    new SalePaymentRequest { AmountTendered = 20m, Method = "Cash" });
            }

            using (var retryScope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = retryScope.ServiceProvider.GetRequiredService<ISalesService>();
                var exception = await Assert.ThrowsAsync<ValidationException>(() => salesService.CreateSaleWithReceiptAsync(
                    CreateRequestSale(requestKey, customerId, saleDate),
                    CreateRequestDetails(productId, quantity: 2, unitPrice: 10m),
                    new SalePaymentRequest { AmountTendered = 20m, Method = "Cash" }));

                Assert.Contains("different sale contents", exception.Message, StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(9, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Sales"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM SaleDetails"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Invoices"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Payments"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Sale' AND Action = 'Create'"));
        }

        [Fact]
        public async Task CreateSaleWithReceiptAsync_ConcurrentSameRequest_ReservesStockAndWritesSideEffectsOnce()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 2, price: 10.00m);
            var requestKey = Guid.NewGuid().ToString("N");
            var saleDate = new DateTime(2026, 11, 28, 4, 30, 0, DateTimeKind.Utc);
            var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            Task<SaleCreationResult> SubmitAsync() => Task.Run(async () =>
            {
                await start.Task;
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                return await salesService.CreateSaleWithReceiptAsync(
                    CreateRequestSale(requestKey, customerId, saleDate),
                    CreateRequestDetails(productId, quantity: 2, unitPrice: 10m),
                    new SalePaymentRequest { AmountTendered = 20m, Method = "Cash" });
            });

            var firstTask = SubmitAsync();
            var secondTask = SubmitAsync();
            start.SetResult(true);
            var results = await Task.WhenAll(firstTask, secondTask);

            Assert.Equal(results[0].Sale.Id, results[1].Sale.Id);
            Assert.Equal(results[0].Sale.InvoiceNo, results[1].Sale.InvoiceNo);
            Assert.Equal(results[0].ReceiptText, results[1].ReceiptText);
            Assert.Equal(0, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Sales"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM SaleDetails"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM StockMovementDetails"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Invoices"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM Payments"));
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Sale' AND Action = 'Create'"));
        }

        [Fact]
        public async Task CreateSaleAsync_PartialPayment_PersistsMatchingPaymentInvoiceAndOutstanding()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 10.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 3, UnitPrice = 10.00m }
            };

            var created = await salesService.CreateSaleAsync(
                sale,
                details,
                new SalePaymentRequest { AmountTendered = 12.00m, Method = "Mobile", ReferenceNo = "MOBILE-REF-1" });

            var payment = await QueryAsync<(decimal Amount, string Method, string Status, string? ReferenceNo)>(
                "SELECT Amount, Method, Status, ReferenceNo FROM Payments WHERE SaleId = @Id", new { created.Id });
            Assert.Equal((12.00m, "Mobile", "Cleared", "MOBILE-REF-1"), Assert.Single(payment));

            var invoice = await QueryAsync<(decimal AmountDue, string Status)>(
                "SELECT AmountDue, Status FROM Invoices WHERE SaleId = @Id", new { created.Id });
            Assert.Equal((18.00m, "Active"), Assert.Single(invoice));

            var outstanding = await QueryAsync<(decimal DebitAmount, decimal CreditAmount, decimal Balance, string Status)>(
                "SELECT DebitAmount, CreditAmount, Balance, Status FROM CustomerOutstandings WHERE SaleId = @Id",
                new { created.Id });
            Assert.Equal((30.00m, 12.00m, 18.00m, "Open"), Assert.Single(outstanding));
        }

        [Fact]
        public async Task CreateSaleAsync_FullyPaidWalkIn_PersistsNullCustomerForSaleInvoiceAndPayment()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, _) = await SeedProductAndCustomerAsync(initialStock: 10, price: 10.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var created = await salesService.CreateSaleAsync(
                new Sale { CustomerId = 0, SaleDate = DateTime.UtcNow },
                new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 2, UnitPrice = 10.00m } });

            var storedSaleCustomerId = await ScalarAsync<int?>(
                "SELECT CustomerId FROM Sales WHERE Id = @Id", new { created.Id });
            Assert.Null(storedSaleCustomerId);

            var invoice = Assert.Single(await QueryAsync<(int? CustomerId, decimal AmountDue, string Status)>(
                "SELECT CustomerId, AmountDue, Status FROM Invoices WHERE SaleId = @Id", new { created.Id }));
            Assert.Null(invoice.CustomerId);
            Assert.Equal(0m, invoice.AmountDue);
            Assert.Equal("Paid", invoice.Status);

            var payment = Assert.Single(await QueryAsync<(int? CustomerId, decimal Amount, string Method, string Status)>(
                "SELECT CustomerId, Amount, Method, Status FROM Payments WHERE SaleId = @Id", new { created.Id }));
            Assert.Null(payment.CustomerId);
            Assert.Equal(20.00m, payment.Amount);
            Assert.Equal("Cash", payment.Method);
            Assert.Equal("Cleared", payment.Status);
            var movementCustomerId = await ScalarAsync<int?>(
                "SELECT CustomerId FROM StockMovements WHERE Reason = @Reason", new { Reason = $"Sale #{created.Id}" });
            Assert.Null(movementCustomerId);
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM CustomerOutstandings WHERE SaleId = @Id", new { created.Id }));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(10.0)]
        public async Task CreateSaleAsync_UnpaidWalkIn_IsRejectedAndLeavesNoWrites(double amountTendered)
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, _) = await SeedProductAndCustomerAsync(initialStock: 10, price: 10.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var exception = await Assert.ThrowsAsync<ValidationException>(() => salesService.CreateSaleAsync(
                new Sale { CustomerId = 0, SaleDate = DateTime.UtcNow },
                new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 2, UnitPrice = 10.00m } },
                new SalePaymentRequest { AmountTendered = (decimal)amountTendered, Method = "Cash" }));

            Assert.Equal("Select a customer to save an unpaid balance. Walk-in sales must be paid in full.", exception.Message);
            Assert.Equal(10, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Sales", new { }));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Invoices", new { }));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Payments", new { }));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovements", new { }));
        }

        [Fact]
        public async Task CreateSaleAsync_DuplicateLines_AggregatesAndWritesOneMovement()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 100, price: 5.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();

            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 0m };
            // Two lines for the same product: qty 2 + qty 3 = 5.
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 2, UnitPrice = 5.00m },
                new SaleDetail { ProductId = productId, Quantity = 3, UnitPrice = 5.00m }
            };

            // Act
            var created = await salesService.CreateSaleAsync(sale, details);

            // Assert — products.StockQuantity decremented by aggregated 5
            var newStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(95, newStock);

            // Assert — only one StockMovementDetails row for the product
            var movementDetails = await CountAsync(
                "SELECT COUNT(*) FROM StockMovementDetails WHERE ProductId = @Id", new { Id = productId });
            Assert.Equal(1, movementDetails);
        }

        [Fact]
        public async Task CreateSaleAsync_InsufficientStock_RollsBackAllWrites()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 1, price: 5.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 10m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 2, UnitPrice = 5.00m }
            };

            // Act + Assert exception
            await Assert.ThrowsAsync<InsufficientStockException>(
                () => salesService.CreateSaleAsync(sale, details));

            // Assert — no side effects: stock unchanged
            var newStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(1, newStock);

            // No sale written
            var saleCount = await CountAsync("SELECT COUNT(*) FROM Sales");
            Assert.Equal(0, saleCount);

            // No sale details
            var saleDetailCount = await CountAsync("SELECT COUNT(*) FROM SaleDetails");
            Assert.Equal(0, saleDetailCount);

            // No stock movement
            var movementCount = await CountAsync("SELECT COUNT(*) FROM StockMovements");
            Assert.Equal(0, movementCount);

            // No invoice
            var invoiceCount = await CountAsync("SELECT COUNT(*) FROM Invoices");
            Assert.Equal(0, invoiceCount);

            // No customer outstanding
            var outstandingCount = await CountAsync("SELECT COUNT(*) FROM CustomerOutstandings");
            Assert.Equal(0, outstandingCount);

            // No sale audit row
            var auditCount = await CountAsync(
                "SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Sale' AND Action = 'Create'");
            Assert.Equal(0, auditCount);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, true)]
        public async Task CreateSaleAsync_InactiveOrDeletedProduct_RollsBackWithoutChangingProduct(bool isActive, bool isDeleted)
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 5, price: 5.00m);

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await connection.ExecuteAsync(
                    "UPDATE Products SET IsActive = @IsActive, IsDeleted = @IsDeleted WHERE Id = @Id",
                    new { Id = productId, IsActive = isActive, IsDeleted = isDeleted });
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 5.00m }
            };

            await Assert.ThrowsAsync<ValidationException>(
                () => salesService.CreateSaleAsync(sale, details));

            var stock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            var activeFlag = await ScalarAsync<int>(
                "SELECT IsActive FROM Products WHERE Id = @Id", new { Id = productId });
            var deletedFlag = await ScalarAsync<int>(
                "SELECT IsDeleted FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(5, stock);
            Assert.Equal(isActive ? 1 : 0, activeFlag);
            Assert.Equal(isDeleted ? 1 : 0, deletedFlag);
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Sales"));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM SaleDetails"));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Invoices"));
        }

        [Fact]
        public async Task CreateSaleAsync_AuditInsertFailure_RollsBackAllWrites()
        {
            const string triggerName = "TR_RejectChangeDateLogInsert";

            // This test creates a database trigger and therefore runs only against
            // the fixture's disposable Testcontainer, never an external database.
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 50, price: 10.00m);

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await connection.ExecuteAsync(
                    $"CREATE TRIGGER `{triggerName}` BEFORE INSERT ON `ChangeDateLogs` FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'forced audit insert failure'");
            }

            try
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 30m };
                var details = new List<SaleDetail>
                {
                    new SaleDetail { ProductId = productId, Quantity = 3, UnitPrice = 10.00m }
                };

                // The production AuditService reaches MySQL; the trigger rejects its
                // real INSERT and the active sale transaction must roll back.
                var exception = await Assert.ThrowsAsync<MySqlException>(
                    () => salesService.CreateSaleAsync(sale, details));
                Assert.Equal(1644, exception.Number);

                var newStock = await ScalarAsync<int>(
                    "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
                Assert.Equal(50, newStock);

                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Sales"));
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM SaleDetails"));
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Invoices"));
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM CustomerOutstandings"));
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM ChangeDateLogs"));
            }
            finally
            {
                await using var connection = new MySqlConnection(_fixture.ConnectionString);
                await connection.OpenAsync();
                await connection.ExecuteAsync($"DROP TRIGGER IF EXISTS `{triggerName}`");
            }

        }

        [Fact]
        public async Task CreateSaleAsync_NoOutstandingForZeroTotalSale()
        {
            // Arrange — sale with TotalAmount = 0 (e.g. free issue, fully-discounted
            // promotion). The Phase 2 rule in SalesService.CreateSaleAsync is:
            //   if (CustomerId > 0 && TotalAmount > 0m) → add CustomerOutstanding
            // A zero-total sale skips the outstanding row even when CustomerId is set.
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 50, price: 5.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
            var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 0m };
            var details = new List<SaleDetail>
            {
                new SaleDetail { ProductId = productId, Quantity = 2, UnitPrice = 0m }
            };

            // Act
            var created = await salesService.CreateSaleAsync(sale, details);

            // Assert — sale was created, no customer outstanding
            Assert.NotEqual(0, created.Id);
            var saleCount = await CountAsync("SELECT COUNT(*) FROM Sales WHERE Id = @Id", new { created.Id });
            Assert.Equal(1, saleCount);
            var outstandingForCustomer = await CountAsync(
                "SELECT COUNT(*) FROM CustomerOutstandings WHERE CustomerId = @Id",
                new { Id = customerId });
            Assert.Equal(0, outstandingForCustomer);
        }

        [Fact]
        public async Task VoidSaleAsync_ConcurrentPaymentPosting_LeavesNoUnreturnedPostedPayment()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            int pendingPaymentId;
            string pendingPaymentNo;
            DateTime? pendingPaymentVersion;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } },
                    new SalePaymentRequest { AmountTendered = 0m, Method = "Cash" });
                saleId = created.Id;

                var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                var pending = await paymentService.AddAsync(new Payment
                {
                    PaymentNo = "PAY-PENDING-RACE",
                    PaymentType = "Customer",
                    CustomerId = customerId,
                    SaleId = saleId,
                    Amount = 40m,
                    Method = "Card",
                    Status = "Pending"
                });
                pendingPaymentId = pending.Id;
                pendingPaymentNo = pending.PaymentNo;
                pendingPaymentVersion = pending.UpdatedAt;
            }

            // Hold the sale's InnoDB row lock before starting either service operation.
            // Both operations must reach a real MySQL row-lock wait before we release it.
            await using var lockConnection = new MySqlConnection(_fixture.ConnectionString);
            await lockConnection.OpenAsync();
            await using var lockTransaction = await lockConnection.BeginTransactionAsync();
            var lockedSaleId = await lockConnection.QuerySingleAsync<int>(
                "SELECT Id FROM Sales WHERE Id = @SaleId FOR UPDATE",
                new { SaleId = saleId },
                transaction: lockTransaction);
            Assert.Equal(saleId, lockedSaleId);

            var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var postingTask = Task.Run<Exception?>(async () =>
            {
                await start.Task;
                using var scope = _fixture.ServiceProvider.CreateScope();
                var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                try
                {
                    await paymentService.ProcessPaymentAsync(new Payment
                    {
                        Id = pendingPaymentId,
                        PaymentNo = pendingPaymentNo,
                        PaymentType = "Customer",
                        CustomerId = customerId,
                        SaleId = saleId,
                        Amount = 40m,
                        Method = "Card",
                        Status = "Cleared",
                        UpdatedAt = pendingPaymentVersion
                    });
                    return null;
                }
                catch (Exception exception)
                {
                    return exception;
                }
            });
            var voidTask = Task.Run<Exception?>(async () =>
            {
                await start.Task;
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                try
                {
                    await salesService.VoidSaleAsync(saleId, "Concurrent payment/void race");
                    return null;
                }
                catch (Exception exception)
                {
                    return exception;
                }
            });

            start.SetResult(true);
            var observedWaiters = false;
            Exception? lockMonitorFailure = null;
            try
            {
                observedWaiters = await WaitForSaleRowLockWaitersAsync(expectedWaiters: 2, timeout: TimeSpan.FromSeconds(10));
            }
            catch (Exception exception)
            {
                lockMonitorFailure = exception;
            }
            finally
            {
                await lockTransaction.CommitAsync();
            }

            var postingException = await postingTask;
            var voidException = await voidTask;

            Assert.True(observedWaiters, $"Expected both service operations to wait on the held Sales row lock. Monitor failure: {lockMonitorFailure}");
            Assert.Null(voidException);
            Assert.True(postingException == null || postingException is ValidationException,
                $"Payment posting should either win or cleanly reject after void; got {postingException}");
            Assert.Equal("Voided", await ScalarAsync<string>("SELECT Status FROM Sales WHERE Id = @SaleId", new { SaleId = saleId }));
            Assert.Equal("Voided", await ScalarAsync<string>("SELECT Status FROM Invoices WHERE SaleId = @SaleId", new { SaleId = saleId }));
            Assert.Equal(0m, await ScalarAsync<decimal>("SELECT Balance FROM CustomerOutstandings WHERE SaleId = @SaleId", new { SaleId = saleId }));

            var payments = await QueryAsync<(decimal Amount, string Status, bool IsDeleted)>(
                "SELECT Amount, Status, IsDeleted FROM Payments WHERE SaleId = @SaleId ORDER BY Id",
                new { SaleId = saleId });
            Assert.All(payments, payment => Assert.False(payment.IsDeleted));
            var settledLedgerTotal = payments
                .Where(payment => payment.Status == "Cleared" || payment.Status == "Completed" || payment.Status == "Reversed")
                .Sum(payment => payment.Amount);
            Assert.Equal(0m, settledLedgerTotal);

            if (postingException == null)
            {
                var posted = Assert.Single(payments, payment => payment.Amount > 0m && payment.Status == "Cleared");
                Assert.Equal((40m, "Cleared"), (posted.Amount, posted.Status));
                var reversal = Assert.Single(payments, payment => payment.Amount < 0m && payment.Status == "Reversed");
                Assert.Equal((-40m, "Reversed"), (reversal.Amount, reversal.Status));
            }
            else
            {
                var pending = Assert.Single(payments);
                Assert.Equal((40m, "Pending", false), pending);
                Assert.Equal(0, payments.Count(payment => payment.Status == "Cleared" || payment.Status == "Completed" || payment.Status == "Reversed"));
            }
        }

        [Fact]
        public async Task ProcessPaymentAsync_ConcurrentSalePayments_CannotOverApplyInvoiceOrReceivable()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            int firstPaymentId;
            int secondPaymentId;
            string firstPaymentNo;
            string secondPaymentNo;
            DateTime? firstPaymentVersion;
            DateTime? secondPaymentVersion;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } },
                    new SalePaymentRequest { AmountTendered = 0m, Method = "Cash" });
                saleId = created.Id;

                var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                var firstPending = await paymentService.AddAsync(new Payment
                {
                    PaymentNo = "PAY-RACE-OVERPAY-70",
                    PaymentType = "Customer",
                    CustomerId = customerId,
                    SaleId = saleId,
                    Amount = 70m,
                    Method = "Cash",
                    Status = "Pending"
                });
                var secondPending = await paymentService.AddAsync(new Payment
                {
                    PaymentNo = "PAY-RACE-OVERPAY-50",
                    PaymentType = "Customer",
                    CustomerId = customerId,
                    SaleId = saleId,
                    Amount = 50m,
                    Method = "Card",
                    Status = "Pending"
                });

                firstPaymentId = firstPending.Id;
                firstPaymentNo = firstPending.PaymentNo;
                firstPaymentVersion = firstPending.UpdatedAt;
                secondPaymentId = secondPending.Id;
                secondPaymentNo = secondPending.PaymentNo;
                secondPaymentVersion = secondPending.UpdatedAt;
            }

            // Hold the sale row so both independent scopes reach the same database
            // serialization point before either payment can read the ledger balance.
            await using var lockConnection = new MySqlConnection(_fixture.ConnectionString);
            await lockConnection.OpenAsync();
            await using var lockTransaction = await lockConnection.BeginTransactionAsync();
            var lockedSaleId = await lockConnection.QuerySingleAsync<int>(
                "SELECT Id FROM Sales WHERE Id = @SaleId FOR UPDATE",
                new { SaleId = saleId },
                transaction: lockTransaction);
            Assert.Equal(saleId, lockedSaleId);

            var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<Exception?> PostPendingPaymentAsync(int paymentId, string paymentNo, decimal amount, string method, DateTime? version) =>
                Task.Run<Exception?>(async () =>
                {
                    await start.Task;
                    using var scope = _fixture.ServiceProvider.CreateScope();
                    var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                    try
                    {
                        await paymentService.ProcessPaymentAsync(new Payment
                        {
                            Id = paymentId,
                            PaymentNo = paymentNo,
                            PaymentType = "Customer",
                            CustomerId = customerId,
                            SaleId = saleId,
                            Amount = amount,
                            Method = method,
                            Status = "Cleared",
                            UpdatedAt = version
                        });
                        return null;
                    }
                    catch (Exception exception)
                    {
                        return exception;
                    }
                });

            var firstPost = PostPendingPaymentAsync(firstPaymentId, firstPaymentNo, 70m, "Cash", firstPaymentVersion);
            var secondPost = PostPendingPaymentAsync(secondPaymentId, secondPaymentNo, 50m, "Card", secondPaymentVersion);
            start.SetResult(true);

            var observedWaiters = false;
            Exception? lockMonitorFailure = null;
            try
            {
                observedWaiters = await WaitForSaleRowLockWaitersAsync(expectedWaiters: 2, timeout: TimeSpan.FromSeconds(10));
            }
            catch (Exception exception)
            {
                lockMonitorFailure = exception;
            }
            finally
            {
                await lockTransaction.CommitAsync();
            }

            var outcomes = await Task.WhenAll(firstPost, secondPost);
            Assert.True(observedWaiters, $"Expected both payment posts to wait on the held Sales row lock. Monitor failure: {lockMonitorFailure}");
            Assert.Equal(1, outcomes.Count(exception => exception == null));
            Assert.Equal(1, outcomes.Count(exception => exception is ValidationException));

            var payments = await QueryAsync<(decimal Amount, string Status, bool IsDeleted)>(
                "SELECT Amount, Status, IsDeleted FROM Payments WHERE SaleId = @SaleId ORDER BY Id",
                new { SaleId = saleId });
            Assert.Equal(2, payments.Count);
            Assert.All(payments, payment => Assert.False(payment.IsDeleted));
            var postedPayment = Assert.Single(payments, payment => payment.Status == "Cleared");
            var unpostedPayment = Assert.Single(payments, payment => payment.Status == "Pending");
            Assert.Contains(postedPayment.Amount, new[] { 50m, 70m });
            Assert.Contains(unpostedPayment.Amount, new[] { 50m, 70m });
            Assert.NotEqual(postedPayment.Amount, unpostedPayment.Amount);

            var invoice = Assert.Single(await QueryAsync<(decimal AmountDue, string Status)>(
                "SELECT AmountDue, Status FROM Invoices WHERE SaleId = @SaleId",
                new { SaleId = saleId }));
            var outstanding = Assert.Single(await QueryAsync<(decimal CreditAmount, decimal Balance, string Status)>(
                "SELECT CreditAmount, Balance, Status FROM CustomerOutstandings WHERE SaleId = @SaleId",
                new { SaleId = saleId }));
            Assert.Equal((100m - postedPayment.Amount, "Active"), invoice);
            Assert.Equal((postedPayment.Amount, invoice.AmountDue, "Open"), outstanding);
            Assert.Equal("Completed", await ScalarAsync<string>("SELECT Status FROM Sales WHERE Id = @SaleId", new { SaleId = saleId }));
        }

        [Fact]
        public async Task VoidSaleAsync_FullyPaidSale_PreservesReceiptAndVoidsPaidInvoiceWithoutCustomerCredit()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } });
                saleId = created.Id;

                var voided = await salesService.VoidSaleAsync(saleId, "Customer changed mind");
                Assert.Equal("Voided", voided.Status);
            }

            var payments = await QueryAsync<(int Id, string PaymentNo, decimal Amount, string Status, string? ReferenceNo, bool IsDeleted)>(
                "SELECT Id, PaymentNo, Amount, Status, ReferenceNo, IsDeleted FROM Payments WHERE SaleId = @SaleId ORDER BY Id",
                new { SaleId = saleId });
            Assert.Equal(2, payments.Count);
            Assert.Equal((100m, "Cleared"), (payments[0].Amount, payments[0].Status));
            Assert.Equal((-100m, "Reversed"), (payments[1].Amount, payments[1].Status));
            Assert.Equal(payments[0].PaymentNo, payments[1].ReferenceNo);
            Assert.All(payments, payment => Assert.False(payment.IsDeleted));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM CustomerOutstandings WHERE SaleId = @SaleId", new { SaleId = saleId }));
            var invoice = Assert.Single(await QueryAsync<(decimal AmountDue, string Status)>(
                "SELECT AmountDue, Status FROM Invoices WHERE SaleId = @SaleId", new { SaleId = saleId }));
            Assert.Equal((0m, "Voided"), invoice);
            Assert.Equal(1, await CountAsync(
                "SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Payment' AND EntityId = @Id AND Action = 'Reverse'",
                new { Id = payments[1].Id }));
            Assert.Equal("Voided", await ScalarAsync<string>("SELECT Status FROM Sales WHERE Id = @SaleId", new { SaleId = saleId }));
            Assert.Equal(10, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @ProductId", new { ProductId = productId }));

            using var duplicateScope = _fixture.ServiceProvider.CreateScope();
            var duplicateService = duplicateScope.ServiceProvider.GetRequiredService<ISalesService>();
            await Assert.ThrowsAsync<ValidationException>(() => duplicateService.VoidSaleAsync(saleId, "Duplicate request"));
            Assert.Equal(2, await CountAsync("SELECT COUNT(*) FROM Payments WHERE SaleId = @SaleId", new { SaleId = saleId }));
        }

        [Fact]
        public async Task VoidSaleAsync_PartialPayment_ReversesOnly40AndCloses60Receivable()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } },
                    new SalePaymentRequest { AmountTendered = 40m, Method = "Card", ReferenceNo = "CARD-40" });
                saleId = created.Id;

                await salesService.VoidSaleAsync(saleId, "Customer changed mind");
            }

            var payments = await QueryAsync<(int Id, string PaymentNo, decimal Amount, string Status, string? ReferenceNo, bool IsDeleted)>(
                "SELECT Id, PaymentNo, Amount, Status, ReferenceNo, IsDeleted FROM Payments WHERE SaleId = @SaleId ORDER BY Id",
                new { SaleId = saleId });
            Assert.Equal(2, payments.Count);
            Assert.Equal((40m, "Cleared"), (payments[0].Amount, payments[0].Status));
            Assert.Equal((-40m, "Reversed"), (payments[1].Amount, payments[1].Status));
            Assert.Equal(payments[0].PaymentNo, payments[1].ReferenceNo);
            Assert.All(payments, payment => Assert.False(payment.IsDeleted));

            var outstanding = Assert.Single(await QueryAsync<(decimal DebitAmount, decimal CreditAmount, decimal Balance, string Status)>(
                "SELECT DebitAmount, CreditAmount, Balance, Status FROM CustomerOutstandings WHERE SaleId = @SaleId",
                new { SaleId = saleId }));
            Assert.Equal((100m, 100m, 0m, "Cleared"), outstanding);
            var invoice = Assert.Single(await QueryAsync<(decimal AmountDue, string Status)>(
                "SELECT AmountDue, Status FROM Invoices WHERE SaleId = @SaleId", new { SaleId = saleId }));
            Assert.Equal((60m, "Voided"), invoice);
            Assert.Equal(1, await CountAsync(
                "SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'CustomerOutstanding' AND EntityId = @Id AND Action = 'VoidCredit'",
                new { Id = await ScalarAsync<int>("SELECT Id FROM CustomerOutstandings WHERE SaleId = @SaleId", new { SaleId = saleId }) }));
            Assert.Equal(10, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @ProductId", new { ProductId = productId }));
        }

        [Fact]
        public async Task VoidSaleAsync_OnAccountSale_ClosesFullOutstandingWithoutPaymentRow()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } },
                    new SalePaymentRequest { AmountTendered = 0m, Method = "Cash" });
                saleId = created.Id;
                await salesService.VoidSaleAsync(saleId, "Customer changed mind");
            }

            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Payments WHERE SaleId = @SaleId", new { SaleId = saleId }));
            var outstanding = Assert.Single(await QueryAsync<(decimal DebitAmount, decimal CreditAmount, decimal Balance, string Status)>(
                "SELECT DebitAmount, CreditAmount, Balance, Status FROM CustomerOutstandings WHERE SaleId = @SaleId",
                new { SaleId = saleId }));
            Assert.Equal((100m, 100m, 0m, "Cleared"), outstanding);
            var invoice = Assert.Single(await QueryAsync<(decimal AmountDue, string Status)>(
                "SELECT AmountDue, Status FROM Invoices WHERE SaleId = @SaleId", new { SaleId = saleId }));
            Assert.Equal((100m, "Voided"), invoice);
        }

        [Fact]
        public async Task VoidSaleAsync_RequiredReversalAuditFailure_RollsBackAllWrites()
        {
            const string triggerName = "TR_RejectVoidAuditInsert";
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 10, price: 100.00m);

            int saleId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var created = await salesService.CreateSaleAsync(
                    new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow },
                    new List<SaleDetail> { new SaleDetail { ProductId = productId, Quantity = 1, UnitPrice = 100m } },
                    new SalePaymentRequest { AmountTendered = 40m, Method = "Card" });
                saleId = created.Id;
            }

            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await connection.ExecuteAsync(
                    $"CREATE TRIGGER `{triggerName}` BEFORE INSERT ON `ChangeDateLogs` FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'forced required audit failure'");
            }

            try
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var exception = await Assert.ThrowsAsync<MySqlException>(
                    () => salesService.VoidSaleAsync(saleId, "Audit rollback check"));
                Assert.Equal(1644, exception.Number);

                var payment = Assert.Single(await QueryAsync<(decimal Amount, string Status, bool IsDeleted)>(
                    "SELECT Amount, Status, IsDeleted FROM Payments WHERE SaleId = @SaleId AND Amount > 0",
                    new { SaleId = saleId }));
                Assert.Equal((40m, "Cleared", false), payment);
                Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM Payments WHERE SaleId = @SaleId AND Amount < 0", new { SaleId = saleId }));
                Assert.Equal("Completed", await ScalarAsync<string>("SELECT Status FROM Sales WHERE Id = @SaleId", new { SaleId = saleId }));
                Assert.Equal(9, await ScalarAsync<int>("SELECT StockQuantity FROM Products WHERE Id = @ProductId", new { ProductId = productId }));
                var outstanding = Assert.Single(await QueryAsync<(decimal Balance, string Status)>(
                    "SELECT Balance, Status FROM CustomerOutstandings WHERE SaleId = @SaleId", new { SaleId = saleId }));
                Assert.Equal((60m, "Open"), outstanding);
                Assert.Equal("Active", await ScalarAsync<string>("SELECT Status FROM Invoices WHERE SaleId = @SaleId", new { SaleId = saleId }));
            }
            finally
            {
                await using var connection = new MySqlConnection(_fixture.ConnectionString);
                await connection.OpenAsync();
                await connection.ExecuteAsync($"DROP TRIGGER IF EXISTS `{triggerName}`");
            }
        }

        [Fact]
        public async Task CreateSaleAsync_TwoConcurrentSalesForLastUnit_OnlyOneSucceeds()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 1, price: 5.00m);

            // Act — two parallel sales, each requesting the only unit.
            // The UoW lifetime is scoped, so we create two independent scopes and
            // resolve a fresh ISalesService from each.
            var (s1, s2) = await RunTwoConcurrentAsync(productId, customerId);

            // Assert — exactly one succeeded and one threw InsufficientStockException
            var successes = new[] { s1, s2 }.Count(x => x.success);
            var failures = new[] { s1, s2 }.Count(x => !x.success);
            Assert.Equal(1, successes);
            Assert.Equal(1, failures);

            // Final stock is 0 (the loser never decremented it)
            var finalStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(0, finalStock);
        }

        [Fact]
        public async Task CreateSaleAsync_InvoiceNumbers_AreMonotonicAcrossConcurrentSales()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, customerId) = await SeedProductAndCustomerAsync(initialStock: 100, price: 5.00m);

            // Act — 5 parallel sales, one unit each.
            var outcomes = await RunFiveConcurrentAsync(productId, customerId, quantityPerSale: 1);

            // Assert — all 5 succeeded
            Assert.All(outcomes, o => Assert.True(o.success, "expected all 5 concurrent sales to succeed"));

            // Assert — Sales is the constrained lookup source, and every linked
            // Invoices row stores the same unique, monotonic generated number.
            var sales = await QueryAsync<(int SaleId, string InvoiceNo)>(
                "SELECT Id AS SaleId, InvoiceNo FROM Sales ORDER BY InvoiceNo");
            var invoices = await QueryAsync<(int SaleId, string InvoiceNo)>(
                "SELECT SaleId, InvoiceNo FROM Invoices ORDER BY InvoiceNo");
            Assert.Equal(5, sales.Count);
            Assert.Equal(5, invoices.Count);
            var distinct = new HashSet<string>(sales.Select(sale => sale.InvoiceNo));
            Assert.Equal(5, distinct.Count);
            var yearPrefix = $"INV-{DateTime.UtcNow.Year}-";
            Assert.All(sales, sale => Assert.StartsWith(yearPrefix, sale.InvoiceNo));
            Assert.All(sales, sale => Assert.Equal(
                sale.InvoiceNo,
                invoices.Single(invoice => invoice.SaleId == sale.SaleId).InvoiceNo));

            // Parse the 6-digit sequence and verify it is exactly 1..5
            var seqs = sales
                .Select(sale => int.Parse(sale.InvoiceNo.Substring(sale.InvoiceNo.Length - 6)))
                .OrderBy(x => x)
                .ToList();
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, seqs);
        }

        [Fact]
        public async Task GetByInvoiceNoAsync_LegacyDuplicateRows_ThrowsActionableError()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            const string invoiceNo = "INV-LEGACY-LOOKUP-DUPLICATE-001";
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                await connection.ExecuteAsync("ALTER TABLE Sales DROP INDEX `UX_Sales_InvoiceNo`");
                await connection.ExecuteAsync(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, @InvoiceNo), (NULL, UTC_TIMESTAMP(), 1.00, @InvoiceNo)",
                    new { InvoiceNo = invoiceNo });
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<ISaleRepository>();
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => repository.GetByInvoiceNoAsync(invoiceNo));

            Assert.Contains("ambiguous", exception.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(invoiceNo, exception.Message, StringComparison.Ordinal);
            Assert.Contains("migration 021", exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        // ─── helpers for concurrent-sale tests ───

        private async Task<(bool success, int saleId, Exception? error)> RunOneAsync(
            int productId, int customerId, int quantity)
        {
            try
            {
                using var scope = _fixture.ServiceProvider.CreateScope();
                var salesService = scope.ServiceProvider.GetRequiredService<ISalesService>();
                var sale = new Sale { CustomerId = customerId, SaleDate = DateTime.UtcNow, TotalAmount = 5m * quantity };
                var details = new List<SaleDetail>
                {
                    new SaleDetail { ProductId = productId, Quantity = quantity, UnitPrice = 5.00m }
                };
                var created = await salesService.CreateSaleAsync(sale, details);
                return (true, created.Id, null);
            }
            catch (Exception ex)
            {
                return (false, 0, ex);
            }
        }

        private async Task<((bool success, int saleId, Exception? error) first, (bool success, int saleId, Exception? error) second)>
            RunTwoConcurrentAsync(int productId, int customerId)
        {
            var t1 = Task.Run(() => RunOneAsync(productId, customerId, 1));
            var t2 = Task.Run(() => RunOneAsync(productId, customerId, 1));
            await Task.WhenAll(t1, t2);
            return (t1.Result, t2.Result);
        }

        private async Task<List<(bool success, int saleId, Exception? error)>> RunFiveConcurrentAsync(
            int productId, int customerId, int quantityPerSale)
        {
            var tasks = Enumerable.Range(0, 5)
                .Select(_ => Task.Run(() => RunOneAsync(productId, customerId, quantityPerSale)))
                .ToArray();
            await Task.WhenAll(tasks);
            return tasks.Select(t => t.Result).ToList();
        }
    }
}
