using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// End-to-end integration tests for <see cref="PurchaseService"/> against a
    /// real MySQL testcontainer. Mirrors the Phase 2b sales-test pattern:
    /// - Reset + re-init migrations per test via <see cref="MySqlContainerFixture"/>.
    /// - Inline SQL <c>INSERT</c> to seed master data (Supplier, Product) using the
    ///   fixture's connection string (avoids sharing a UoW transaction with the test).
    /// - Read-back assertions via fresh Dapper <c>SELECT</c> against the live MySQL.
    /// </summary>
    [Collection(nameof(MySqlContainerCollection))]
    public class PurchaseServiceIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public PurchaseServiceIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        private async Task<(int productId, int supplierId, int userId)> SeedProductAndSupplierAsync(
            int initialStock, decimal price, string sku = "PUR-SKU", string supplierCode = "PUR-SUP")
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            const string insertSupplier = @"
INSERT INTO Suppliers (Code, Name, Address, Phone, Email, ContactPerson, TaxId, CreditLimit, PaymentTermDays, IsActive, IsDeleted)
VALUES (@Code, @Name, '1 Supplier St', '555-0002', 'sup@test.local', 'Test Supplier', 'TAX-001', 100000, 30, 1, 0);
SELECT LAST_INSERT_ID();";
            var supplierId = (int)await conn.ExecuteScalarAsync<long>(
                insertSupplier, new { Code = supplierCode, Name = "Test Supplier" });

            const string insertProduct = @"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, @Name, @Price, @Stock, 1, 0);
SELECT LAST_INSERT_ID();";
            var productId = (int)await conn.ExecuteScalarAsync<long>(
                insertProduct, new { Sku = sku, Name = "Test Product", Price = price, Stock = initialStock });

            var userId = await SeedPurchaseActorAsync();
            return (productId, supplierId, userId);
        }

        private async Task<int> SeedPurchaseActorAsync()
        {
            await using var conn = new MySqlConnection(_fixture.ConnectionString);
            await conn.OpenAsync();

            var username = $"purchase-actor-{Guid.NewGuid():N}";
            const string insertUser = @"
INSERT INTO Users (Username, PasswordHash, Email, FullName, IsActive, IsDeleted)
VALUES (@Username, 'integration-test-hash', @Email, 'Purchase Integration Test', 1, 0);
SELECT LAST_INSERT_ID();";
            return (int)await conn.ExecuteScalarAsync<long>(insertUser, new
            {
                Username = username,
                Email = $"{username}@test.local"
            });
        }

        private static IPurchaseService CreatePurchaseService(IServiceScope scope, int userId)
        {
            var session = scope.ServiceProvider.GetRequiredService<IUserSession>();
            session.CurrentUser = new User
            {
                Id = userId,
                Username = $"purchase-actor-{userId}",
                FullName = "Purchase Integration Test"
            };
            session.Roles = new[] { new Role { Code = "Admin", Name = "Administrator" } };
            return scope.ServiceProvider.GetRequiredService<IPurchaseService>();
        }

        private async Task<(int productId, int userId, int purchaseId, int deletedDetailId, int activeDetailId)>
            CreatePurchaseWithReplacedDetailAsync()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 5, price: 10m);

            int purchaseId;
            int deletedDetailId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                var created = await purchaseService.CreatePurchaseWithDetailsAsync(
                    new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow },
                    new[] { new PurchaseDetail { ProductId = productId, Quantity = 2, UnitPrice = 10m } });
                purchaseId = created.Id;
                deletedDetailId = await ScalarAsync<int>(@"
SELECT Id FROM PurchaseDetails
WHERE PurchaseId = @PurchaseId AND IsDeleted = 0
ORDER BY Id
LIMIT 1", new { PurchaseId = purchaseId });

                await purchaseService.UpdatePurchaseWithDetailsAsync(created,
                    new[] { new PurchaseDetail { ProductId = productId, Quantity = 2, UnitPrice = 10m } });
            }

            var activeDetailId = await ScalarAsync<int>(@"
SELECT Id FROM PurchaseDetails
WHERE PurchaseId = @PurchaseId AND IsDeleted = 0
ORDER BY Id
LIMIT 1", new { PurchaseId = purchaseId });
            return (productId, userId, purchaseId, deletedDetailId, activeDetailId);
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

        [Fact]
        public async Task CreatePurchaseAsync_HappyPath_PersistsOrderWithoutPostingInventory()
        {
            // Arrange — fresh DB, seeded product (initial stock 50) and supplier
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 50, price: 10.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var purchaseService = CreatePurchaseService(scope, userId);
            var purchase = new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow, TotalAmount = 0m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = productId, Quantity = 5, UnitPrice = 10.00m }
            };

            // Act
            var created = await purchaseService.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — purchase row
            Assert.NotEqual(0, created.Id);
            var purchaseRows = await CountAsync("SELECT COUNT(*) FROM Purchases WHERE Id = @Id", new { created.Id });
            Assert.Equal(1, purchaseRows);

            // Assert — purchase details
            var detailCount = await CountAsync(
                "SELECT COUNT(*) FROM PurchaseDetails WHERE PurchaseId = @Id", new { created.Id });
            Assert.Equal(1, detailCount);

            // A purchase order is not on-hand inventory until goods are received.
            var newStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(50, newStock);

            // No stock movement is posted until an actual receipt.
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovementDetails"));

            // Assert — auto-generated purchase-order number with PUR-YYYY-NNNNNN format
            var poNo = await ScalarAsync<string?>(
                "SELECT InvoiceNo FROM Purchases WHERE Id = @Id", new { created.Id });
            Assert.StartsWith($"PUR-{DateTime.UtcNow.Year}-", poNo);
            Assert.Equal("000001", poNo!.Substring(poNo.Length - 6));

            // Assert — InvoiceSequences row exists for the PUR prefix with LastValue=1
            var seqLast = await ScalarAsync<long>(
                "SELECT LastValue FROM InvoiceSequences WHERE Year = @Year AND Prefix = 'PUR'",
                new { Year = DateTime.UtcNow.Year });
            Assert.Equal(1L, seqLast);

            // Assert — supplier outstanding row created for credit purchase (NetAmount=50, PaidAmount=0)
            var outstanding = await QueryAsync<(int SupplierId, int PurchaseId, decimal DebitAmount, decimal CreditAmount, decimal Balance, string Status)>(
                "SELECT SupplierId, PurchaseId, DebitAmount, CreditAmount, Balance, Status FROM SupplierOutstandings WHERE PurchaseId = @Id",
                new { created.Id });
            Assert.Single(outstanding);
            Assert.Equal((supplierId, created.Id, 0m, 50m, 50m, "Open"), outstanding[0]);

            // Assert — purchase audit row in ChangeDateLogs
            var purchaseAudit = await QueryAsync<(string EntityName, int EntityId, string Action)>(
                "SELECT EntityName, EntityId, Action FROM ChangeDateLogs WHERE EntityName = 'Purchase' AND EntityId = @Id",
                new { created.Id });
            Assert.Single(purchaseAudit);
            Assert.Equal(("Purchase", created.Id, "Create"), purchaseAudit[0]);
        }

        [Fact]
        public async Task GetByInvoiceNoAsync_ReturnsPurchaseByExactInvoiceNumber()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 10, price: 4.25m);

            Purchase created;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                created = await purchaseService.CreatePurchaseWithDetailsAsync(
                    new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow },
                    new[] { new PurchaseDetail { ProductId = productId, Quantity = 2, UnitPrice = 4.25m } });
            }

            using var lookupScope = _fixture.ServiceProvider.CreateScope();
            var repository = lookupScope.ServiceProvider.GetRequiredService<IPurchaseRepository>();
            var found = await repository.GetByInvoiceNoAsync(created.InvoiceNo);

            Assert.NotNull(found);
            Assert.Equal(created.Id, found.Id);
            Assert.Equal(created.InvoiceNo, found.InvoiceNo);
        }

        [Fact]
        public async Task CreatePurchaseAsync_ProductNotFound_RollsBackAllWrites()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (_, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 10, price: 5.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var purchaseService = CreatePurchaseService(scope, userId);
            var purchase = new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail>
            {
                // ProductId 9999 does not exist in the seeded Products table.
                new PurchaseDetail { ProductId = 9999, Quantity = 1, UnitPrice = 5.00m }
            };

            // Act + Assert exception
            await Assert.ThrowsAsync<ValidationException>(
                () => purchaseService.CreatePurchaseWithDetailsAsync(purchase, details));

            // Assert — no side effects: no purchase, no details, no movement, no invoice sequence bump, no outstanding, no audit
            var purchaseCount = await CountAsync("SELECT COUNT(*) FROM Purchases");
            Assert.Equal(0, purchaseCount);
            var purchaseDetailCount = await CountAsync("SELECT COUNT(*) FROM PurchaseDetails");
            Assert.Equal(0, purchaseDetailCount);
            var movementCount = await CountAsync("SELECT COUNT(*) FROM StockMovements");
            Assert.Equal(0, movementCount);
            var supplierOutstandingCount = await CountAsync("SELECT COUNT(*) FROM SupplierOutstandings");
            Assert.Equal(0, supplierOutstandingCount);
            var purchaseAuditCount = await CountAsync(
                "SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Purchase' AND Action = 'Create'");
            Assert.Equal(0, purchaseAuditCount);

            // The InvoiceSequences row for PUR was never created (the transaction rolled back before PUR-…-000001 was issued)
            var purSeqCount = await CountAsync(
                "SELECT COUNT(*) FROM InvoiceSequences WHERE Prefix = 'PUR'");
            Assert.Equal(0, purSeqCount);
        }

        [Fact]
        public async Task CreatePurchaseAsync_FullyPaid_NoSupplierOutstanding()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 50, price: 5.00m);

            using var scope = _fixture.ServiceProvider.CreateScope();
            var purchaseService = CreatePurchaseService(scope, userId);
            // NetAmount = 25 (5 qty * 5 price), PaidAmount = 25 (fully paid)
            var purchase = new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow, PaidAmount = 25m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = productId, Quantity = 5, UnitPrice = 5.00m }
            };

            // Act
            var created = await purchaseService.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — purchase created, no supplier outstanding
            Assert.NotEqual(0, created.Id);
            var supplierOutstanding = await CountAsync(
                "SELECT COUNT(*) FROM SupplierOutstandings WHERE SupplierId = @Id",
                new { Id = supplierId });
            Assert.Equal(0, supplierOutstanding);
        }

        [Fact]
        public async Task PurchaseLifecycle_PartialReceiptReplayAndRemainder_PostsEachQuantityOnce()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 50, price: 10.00m);

            // Create the purchase first (so we have an Id to receive against).
            int purchaseId;
            int detailId1;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                var purchase = new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow };
                var details = new List<PurchaseDetail>
                {
                    new PurchaseDetail { ProductId = productId, Quantity = 5, UnitPrice = 10.00m }
                };
                var created = await purchaseService.CreatePurchaseWithDetailsAsync(purchase, details);
                purchaseId = created.Id;
                detailId1 = (await QueryAsync<int>(
                    "SELECT Id FROM PurchaseDetails WHERE PurchaseId = @Id ORDER BY Id LIMIT 1", new { Id = purchaseId })).Single();
            }

            var stockAfterOrder = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(50, stockAfterOrder);
            var movementCountBefore = await CountAsync("SELECT COUNT(*) FROM StockMovements");
            Assert.Equal(0, movementCountBefore);

            // Act — receive 3 of the 5 units ordered
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                await purchaseService.ReceivePurchaseAsync(purchaseId, userId, new List<(int, int)>
                {
                    (detailId1, 3)
                });
            }

            // Assert — stock incremented by 3 (50 → 53)
            var newStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(53, newStock);

            // Assert — first receipt creates one movement for the received delta only.
            var movementCountAfter = await CountAsync("SELECT COUNT(*) FROM StockMovements");
            Assert.Equal(movementCountBefore + 1, movementCountAfter);

            // Act — replaying the same cumulative target must be a no-op for stock and movement.
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                await purchaseService.ReceivePurchaseAsync(purchaseId, userId, new List<(int, int)>
                {
                    (detailId1, 3)
                });
            }

            var stockAfterReplay = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(53, stockAfterReplay);
            var movementCountAfterReplay = await CountAsync("SELECT COUNT(*) FROM StockMovements");
            Assert.Equal(movementCountAfter, movementCountAfterReplay);
            var firstReceiptMovement = await QueryAsync<(string MovementNo, int Quantity)>(@"
SELECT sm.MovementNo, smd.Quantity
FROM StockMovements sm
INNER JOIN StockMovementDetails smd ON smd.StockMovementId = sm.Id
WHERE smd.ProductId = @ProductId
ORDER BY sm.Id ASC
LIMIT 1", new { ProductId = productId });
            Assert.Single(firstReceiptMovement);
            Assert.Equal(3, firstReceiptMovement[0].Quantity);
            var receivedQuantity = await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = detailId1 });
            Assert.Equal(3, receivedQuantity);

            // Assert — purchase status updated to "PartiallyReceived"
            var status = await ScalarAsync<string?>(
                "SELECT Status FROM Purchases WHERE Id = @Id", new { Id = purchaseId });
            Assert.Equal("PartiallyReceived", status);

            // Finish receipt at cumulative target 5; only the remaining two units are posted.
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                await purchaseService.ReceivePurchaseAsync(purchaseId, userId, new List<(int, int)>
                {
                    (detailId1, 5)
                });
            }

            var finalStock = await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId });
            Assert.Equal(55, finalStock);
            Assert.Equal(2, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
            var receiptMovements = await QueryAsync<(string MovementNo, int Quantity)>(@"
SELECT sm.MovementNo, smd.Quantity
FROM StockMovements sm
INNER JOIN StockMovementDetails smd ON smd.StockMovementId = sm.Id
WHERE smd.ProductId = @ProductId
ORDER BY sm.Id ASC", new { ProductId = productId });
            Assert.Equal(new[] { 3, 2 }, receiptMovements.Select(movement => movement.Quantity));
            Assert.Equal(2, receiptMovements.Select(movement => movement.MovementNo).Distinct().Count());
            Assert.Equal(5, await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = detailId1 }));
            Assert.Equal("Received", await ScalarAsync<string?>(
                "SELECT Status FROM Purchases WHERE Id = @Id", new { Id = purchaseId }));

            // Each non-empty receipt is audited; replaying a target is not.
            var auditCount = await CountAsync(
                "SELECT COUNT(*) FROM ChangeDateLogs WHERE EntityName = 'Purchase' AND Action = 'Receive' AND EntityId = @Id",
                new { Id = purchaseId });
            Assert.Equal(2, auditCount);
        }

        [Fact]
        public async Task GetByPurchaseIdForUpdateAsync_SeesCommittedDetailAfterRepeatableReadSnapshot()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 10, price: 4.25m);

            int purchaseId;
            int detailId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                var created = await purchaseService.CreatePurchaseWithDetailsAsync(
                    new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow },
                    new[] { new PurchaseDetail { ProductId = productId, Quantity = 2, UnitPrice = 4.25m } });
                purchaseId = created.Id;
                detailId = await ScalarAsync<int>(
                    "SELECT Id FROM PurchaseDetails WHERE PurchaseId = @PurchaseId ORDER BY Id LIMIT 1",
                    new { PurchaseId = purchaseId });
            }

            await using var unitOfWork = new MMNextPOS.Infrastructure.MySqlUnitOfWork(_fixture.ConnectionString);
            await unitOfWork.Connection.OpenAsync();
            await unitOfWork.Connection.ExecuteAsync("SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ");
            await unitOfWork.BeginTransactionAsync();

            var staleSnapshot = await unitOfWork.Connection.QuerySingleAsync<int>(new CommandDefinition(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id",
                new { Id = detailId },
                transaction: unitOfWork.Transaction));
            Assert.Equal(0, staleSnapshot);

            await using (var concurrentConnection = new MySqlConnection(_fixture.ConnectionString))
            {
                await concurrentConnection.OpenAsync();
                var changedRows = await concurrentConnection.ExecuteAsync(
                    "UPDATE PurchaseDetails SET ReceivedQuantity = 1 WHERE Id = @Id",
                    new { Id = detailId });
                Assert.Equal(1, changedRows);
            }

            var lockedPurchase = await unitOfWork.Purchases.GetByIdForUpdateAsync(purchaseId);
            Assert.NotNull(lockedPurchase);
            var lockedDetails = await unitOfWork.PurchaseDetails.GetByPurchaseIdForUpdateAsync(purchaseId);
            var currentDetail = Assert.Single(lockedDetails);
            Assert.Equal(1, currentDetail.ReceivedQuantity);

            await unitOfWork.RollbackAsync();
        }

        [Fact]
        public async Task GetByPurchaseIdAsync_ReturnsOnlyActiveDetailsForRequestedPurchase()
        {
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();
            var (productId, supplierId, userId) = await SeedProductAndSupplierAsync(initialStock: 5, price: 4.25m);

            int secondProductId;
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                secondProductId = (int)await connection.ExecuteScalarAsync<long>(@"
INSERT INTO Products (Sku, Name, Price, StockQuantity, IsActive, IsDeleted)
VALUES (@Sku, 'Second Test Product', 6.50, 0, 1, 0);
SELECT LAST_INSERT_ID();", new { Sku = $"PUR-SKU-{Guid.NewGuid():N}" });
            }

            int purchaseId;
            int otherPurchaseId;
            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                var purchase = await purchaseService.CreatePurchaseWithDetailsAsync(
                    new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow },
                    new[]
                    {
                        new PurchaseDetail { ProductId = productId, Quantity = 2, UnitPrice = 4.25m },
                        new PurchaseDetail { ProductId = secondProductId, Quantity = 1, UnitPrice = 6.50m }
                    });
                purchaseId = purchase.Id;

                var otherPurchase = await purchaseService.CreatePurchaseWithDetailsAsync(
                    new Purchase { SupplierId = supplierId, PurchaseDate = DateTime.UtcNow },
                    new[] { new PurchaseDetail { ProductId = productId, Quantity = 1, UnitPrice = 4.25m } });
                otherPurchaseId = otherPurchase.Id;
            }

            int deletedDetailId;
            int expectedActiveDetailId;
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                var detailIds = (await connection.QueryAsync<int>(@"
SELECT Id FROM PurchaseDetails WHERE PurchaseId = @PurchaseId ORDER BY Id",
                    new { PurchaseId = purchaseId })).ToList();
                Assert.Equal(2, detailIds.Count);
                deletedDetailId = detailIds[0];
                expectedActiveDetailId = detailIds[1];
                Assert.Equal(1, await connection.ExecuteAsync(
                    "UPDATE PurchaseDetails SET IsDeleted = 1 WHERE Id = @Id",
                    new { Id = deletedDetailId }));
            }

            await using var unitOfWork = new MMNextPOS.Infrastructure.MySqlUnitOfWork(_fixture.ConnectionString);
            await unitOfWork.Connection.OpenAsync();
            var details = await unitOfWork.PurchaseDetails.GetByPurchaseIdAsync(purchaseId);

            var detail = Assert.Single(details);
            Assert.Equal(expectedActiveDetailId, detail.Id);
            Assert.Equal(purchaseId, detail.PurchaseId);
            Assert.NotEqual(otherPurchaseId, detail.PurchaseId);
        }

        [Fact]
        public async Task ReplacedPurchaseLines_ReceivingAllActiveLines_SetsReceived()
        {
            var (productId, userId, purchaseId, deletedDetailId, activeDetailId) =
                await CreatePurchaseWithReplacedDetailAsync();

            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                await purchaseService.ReceivePurchaseAsync(purchaseId, userId, new[] { (activeDetailId, 2) });
            }

            Assert.Equal(1, await CountAsync(
                "SELECT COUNT(*) FROM PurchaseDetails WHERE Id = @Id AND IsDeleted = 1", new { Id = deletedDetailId }));
            Assert.Equal(0, await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = deletedDetailId }));
            Assert.Equal(2, await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = activeDetailId }));
            Assert.Equal(1, await CountAsync(
                "SELECT COUNT(*) FROM PurchaseDetails WHERE PurchaseId = @Id AND IsDeleted = 0", new { Id = purchaseId }));
            Assert.Equal("Received", await ScalarAsync<string?>(
                "SELECT Status FROM Purchases WHERE Id = @Id", new { Id = purchaseId }));
            Assert.Equal(7, await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
        }

        [Fact]
        public async Task ReceivePurchaseAsync_DeletedDetailId_IsRejectedWithoutPostingStock()
        {
            var (productId, userId, purchaseId, deletedDetailId, activeDetailId) =
                await CreatePurchaseWithReplacedDetailAsync();

            using (var scope = _fixture.ServiceProvider.CreateScope())
            {
                var purchaseService = CreatePurchaseService(scope, userId);
                await Assert.ThrowsAsync<ValidationException>(() => purchaseService.ReceivePurchaseAsync(
                    purchaseId, userId, new[] { (deletedDetailId, 1) }));
            }

            Assert.Equal(0, await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = activeDetailId }));
            Assert.Equal(0, await ScalarAsync<int>(
                "SELECT ReceivedQuantity FROM PurchaseDetails WHERE Id = @Id", new { Id = deletedDetailId }));
            Assert.Equal("Active", await ScalarAsync<string?>(
                "SELECT Status FROM Purchases WHERE Id = @Id", new { Id = purchaseId }));
            Assert.Equal(5, await ScalarAsync<int>(
                "SELECT StockQuantity FROM Products WHERE Id = @Id", new { Id = productId }));
            Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM StockMovements"));
        }
    }
}
