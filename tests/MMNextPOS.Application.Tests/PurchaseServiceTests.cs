using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class PurchaseServiceTests
    {
        private readonly Mock<IPurchaseRepository> _purchaseRepoMock = new();
        private readonly Mock<IPurchaseDetailRepository> _detailRepoMock = new();
        private readonly Mock<IPurchaseReturnRepository> _returnRepoMock = new();
        private readonly Mock<IPurchaseReturnDetailRepository> _returnDetailRepoMock = new();
        private readonly Mock<IProductRepository> _productRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IStockMovementService> _stockMovementMock = new();
        private readonly Mock<IInvoiceNumberGenerator> _invoiceNumberMock = new();
        private readonly Mock<IOutstandingService> _outstandingMock = new();
        private readonly Mock<IPaymentService> _paymentMock = new();

        private IPurchaseService CreateService()
        {
            return new PurchaseService(
                _purchaseRepoMock.Object,
                _detailRepoMock.Object,
                _returnRepoMock.Object,
                _returnDetailRepoMock.Object,
                _productRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object,
                _stockMovementMock.Object,
                _invoiceNumberMock.Object,
                _outstandingMock.Object,
                _paymentMock.Object);
        }

        private void SetupHappyPath(int productId = 1, int initialStock = 0, int supplierId = 5, decimal price = 10m, string invoiceNo = "PUR-2026-000001")
        {
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(productId, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                            .Callback<Purchase, CancellationToken>((p, _) => p.Id = 42)
                            .ReturnsAsync((Purchase p, CancellationToken _) => p);
            _detailRepoMock.Setup(r => r.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync((PurchaseDetail d, CancellationToken _) => { d.Id = 100; return d; });
            _stockMovementMock.Setup(s => s.AddPurchaseMovementAsync(It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                              .ReturnsAsync(new StockMovement { Id = 200 });
            _invoiceNumberMock.Setup(n => n.NextAsync("PUR", It.IsAny<CancellationToken>()))
                              .ReturnsAsync(invoiceNo);
            _outstandingMock.Setup(o => o.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((SupplierOutstanding s, CancellationToken _) => { s.Id = 7; return s; });
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
        }

        // ───────────────────────── Existing behaviour preserved ─────────────────────────

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_HappyPath_PersistsAndUpdatesStock()
        {
            // Arrange
            SetupHappyPath(productId: 1, supplierId: 5, price: 10m);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, TotalAmount = 0m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 5, UnitPrice = 10m }
            };

            // Act
            var result = await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert
            Assert.Equal(42, result.Id);
            _unitOfWorkMock.Verify(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _purchaseRepoMock.Verify(r => r.AddAsync(purchase, It.IsAny<CancellationToken>()), Times.Once);
            // Phase 3 hardening: stock is incremented atomically (not via UpdateAsync).
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(1, 5, It.IsAny<int>(), "Purchase", It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_ProductNotFound_ThrowsValidationException()
        {
            // Arrange
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(false);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 99, Quantity = 1, UnitPrice = 10m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _purchaseRepoMock.Verify(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(r => r.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_ExceptionDuringRepo_RollsBackTransaction()
        {
            // Arrange
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                             .ThrowsAsync(new InvalidOperationException("DB error"));
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail> { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // ───────────────────────── New Phase-3 hardening tests ─────────────────────────

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_AggregatesDuplicateLines_ForSameProduct()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m },
                new PurchaseDetail { ProductId = 1, Quantity = 3, UnitPrice = 10m },
                new PurchaseDetail { ProductId = 2, Quantity = 1, UnitPrice = 7m }
            };
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(2, It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — stock increments use aggregated quantities (2+3=5 for product 1, 1 for product 2)
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(1, 5, It.IsAny<int>(), "Purchase", It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(2, 1, It.IsAny<int>(), "Purchase", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_RoundsLineTotals_HalfEvenToTwoDecimals()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };

            // 0.125m * 1 = 0.125 → banker's round to 2dp = 0.12 (rounds to even).
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 0.125m }
            };
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(1, 1, It.IsAny<int>(), "Purchase", It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);

            Purchase? capturedPurchase = null;
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                             .Callback<Purchase, CancellationToken>((p, _) => capturedPurchase = p)
                             .ReturnsAsync((Purchase p, CancellationToken _) => p);

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert: NetAmount is rounded to 2dp. 0.125 → 0.12 (MidpointRounding.ToEven).
            Assert.NotNull(capturedPurchase);
            Assert.Equal(0.12m, capturedPurchase!.NetAmount);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_SupplierOutstanding_CreatedForCreditPurchase()
        {
            // Arrange
            SetupHappyPath(supplierId: 5, invoiceNo: "PUR-2026-000001");
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 0m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert: SupplierOutstanding row created with Debit=0, Credit=100, Balance=100
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(
                It.Is<SupplierOutstanding>(so =>
                    so.SupplierId == 5 &&
                    so.PurchaseId == 42 &&
                    so.DebitAmount == 0m &&
                    so.CreditAmount == 100m &&
                    so.Balance == 100m &&
                    so.Status == "Open"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_FullyPaid_DoesNotCreateOutstanding()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            // NetAmount = 100, PaidAmount = 100 — fully paid, no outstanding.
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 100m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_AuditFailure_RollsBackEntireTransaction()
        {
            // Arrange
            SetupHappyPath();
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("audit DB down"));
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail> { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } };

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));
            _unitOfWorkMock.Verify(r => r.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(r => r.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_UsesAtomicStockIncrement_AndWritesMovement()
        {
            // Arrange
            var purchase = new Purchase { Id = 42, SupplierId = 5, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            var existingDetails = new List<PurchaseDetail>
            {
                new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, UnitPrice = 10m, ReceivedQuantity = 0 },
                new PurchaseDetail { Id = 11, PurchaseId = 42, ProductId = 2, Quantity = 3, UnitPrice = 7m, ReceivedQuantity = 0 }
            };
            _purchaseRepoMock.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>()))
                             .ReturnsAsync(purchase);
            _detailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                           .ReturnsAsync(existingDetails);
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync(true);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);

            var service = CreateService();

            // Act
            var receivedItems = new List<(int, int)>
            {
                (10, 5),  // receive all 5 of product 1
                (11, 1)   // receive 1 of 3 of product 2
            };
            await service.ReceivePurchaseAsync(42, 1, receivedItems);

            // Assert: atomic stock increment (NOT the old non-atomic AdjustStockAsync)
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(1, 5, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(2, 1, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.AdjustStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            // Stock movement created inside transaction
            _stockMovementMock.Verify(s => s.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
            // Audit inside transaction
            _auditServiceMock.Verify(a => a.LogAsync(nameof(Purchase), 42, "Receive", null, It.IsAny<object>(),
                null, null, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_EmptyDetails_ThrowsValidationException()
        {
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };

            await Assert.ThrowsAsync<ValidationException>(() =>
                service.CreatePurchaseWithDetailsAsync(purchase, Array.Empty<PurchaseDetail>()));
        }

        // ───────────────────────── WP1.2 — payable allocation (finding F-02) ─────────────────────────

        private PostedPurchase CapturePostedPurchase()
        {
            var captured = new PostedPurchase();
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                             .Callback<Purchase, CancellationToken>((p, _) => { p.Id = 42; captured.Purchase = p; })
                             .ReturnsAsync((Purchase p, CancellationToken _) => p);
            _paymentMock.Setup(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                        .Callback<Payment, CancellationToken>((p, _) => captured.Payment = p)
                        .ReturnsAsync((Payment p, CancellationToken _) => p);
            _outstandingMock.Setup(o => o.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()))
                            .Callback<SupplierOutstanding, CancellationToken>((o, _) => captured.Outstanding = o)
                            .ReturnsAsync((SupplierOutstanding o, CancellationToken _) => o);
            return captured;
        }

        private sealed class PostedPurchase
        {
            public Purchase? Purchase;
            public Payment? Payment;
            public SupplierOutstanding? Outstanding;
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_FullyPaidCashPurchase_PostsNoPayable()
        {
            // Arrange
            SetupHappyPath();
            var capture = CapturePostedPurchase();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 100m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — no phantom payable; payment equals the amount paid.
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentMock.Verify(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.NotNull(capture.Payment);
            Assert.Equal(100m, capture.Payment!.Amount);
            Assert.Equal("Supplier", capture.Payment.PaymentType);
            Assert.Equal(42, capture.Payment.PurchaseId);
            Assert.Equal(100m, capture.Purchase!.NetAmount);
            Assert.Equal(100m, capture.Purchase.TotalAmount); // gross subtotal
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_CreditPurchase_PostsPayableAndNoPayment()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 0m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — the payable is posted, but no cash payment is fabricated.
            _paymentMock.Verify(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(
                It.Is<SupplierOutstanding>(so =>
                    so.SupplierId == 5 &&
                    so.PurchaseId == 42 &&
                    so.CreditAmount == 100m &&
                    so.Balance == 100m &&
                    so.Status == "Open"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_PartialPayment_PostsOnlyUnpaidPayable()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 40m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert
            _paymentMock.Verify(p => p.AddAsync(
                It.Is<Payment>(p => p.Amount == 40m && p.PaymentType == "Supplier"),
                It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(
                It.Is<SupplierOutstanding>(so => so.CreditAmount == 60m && so.Balance == 60m),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_Overpayment_PostsSupplierCreditNotPayable()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 120m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — 120 paid on a 100 purchase: payment 120, supplier credit −20, no payable.
            _paymentMock.Verify(p => p.AddAsync(
                It.Is<Payment>(p => p.Amount == 120m), It.IsAny<CancellationToken>()), Times.Once);
            _outstandingMock.Verify(o => o.AddSupplierOutstandingAsync(
                It.Is<SupplierOutstanding>(so =>
                    so.DebitAmount == 20m &&
                    so.CreditAmount == 0m &&
                    so.Balance == -20m &&
                    so.Status == "Credit"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_LineMoneyFields_ArePersistedOnHeader()
        {
            // Arrange
            SetupHappyPath();
            Purchase? capturedPurchase = null;
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                             .Callback<Purchase, CancellationToken>((p, _) => capturedPurchase = p)
                             .ReturnsAsync((Purchase p, CancellationToken _) => { p.Id = 42; return p; });

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 17m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, DiscountAmount = 5m, TaxAmount = 2m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — line: 2 × 10 − 5 + 2 = 17
            Assert.NotNull(capturedPurchase);
            Assert.Equal(20m, capturedPurchase!.TotalAmount);
            Assert.Equal(5m, capturedPurchase.DiscountAmount);
            Assert.Equal(2m, capturedPurchase.TaxAmount);
            Assert.Equal(17m, capturedPurchase.NetAmount);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_HeaderDiscountExceedingNet_ThrowsBeforeStockChanges()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, DiscountAmount = 50m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 20m }
            };

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));

            _productRepoMock.Verify(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _purchaseRepoMock.Verify(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // ───────────────────────── WP1.2b — receive idempotency (F-02b) ─────────────────────────

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_MarksPurchaseAndLinesReceived()
        {
            // Arrange
            SetupHappyPath();
            Purchase? capturedPurchase = null;
            List<PurchaseDetail>? capturedDetails = null;
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                             .Callback<Purchase, CancellationToken>((p, _) => { p.Id = 42; capturedPurchase = p; })
                             .ReturnsAsync((Purchase p, CancellationToken _) => p);
            _detailRepoMock.Setup(r => r.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                           .Callback<PurchaseDetail, CancellationToken>((d, _) => (capturedDetails ??= new List<PurchaseDetail>()).Add(d))
                           .ReturnsAsync((PurchaseDetail d, CancellationToken _) => { d.Id = 100; return d; });

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 20m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m }
            };

            // Act
            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — creation is a goods receipt, so a later receive cannot double-post.
            Assert.NotNull(capturedPurchase);
            Assert.Equal("Received", capturedPurchase!.Status);
            Assert.NotNull(capturedDetails);
            Assert.Single(capturedDetails);
            Assert.Equal(2, capturedDetails![0].ReceivedQuantity);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_RepostingSameQuantity_DoesNotIncrementStockAgain()
        {
            // Arrange — 3 of 5 already received.
            var purchase = new Purchase { Id = 42, SupplierId = 5, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var existingDetails = new List<PurchaseDetail>
            {
                new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, UnitPrice = 10m, ReceivedQuantity = 3 }
            };
            _purchaseRepoMock.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(purchase);
            _detailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(existingDetails);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var service = CreateService();

            // Act — post the same receipt again.
            await service.ReceivePurchaseAsync(42, 1, new List<(int, int)> { (10, 3) });

            // Assert — no stock movement, no duplicate movement/audit row.
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(s => s.AddPurchaseMovementAsync(It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), "Receive", It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_PartialDelta_IncrementsOnlyTheNewQuantity()
        {
            // Arrange — 3 of 5 already received, now receive 5.
            var purchase = new Purchase { Id = 42, SupplierId = 5, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var existingDetails = new List<PurchaseDetail>
            {
                new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, UnitPrice = 10m, ReceivedQuantity = 3 }
            };
            _purchaseRepoMock.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(purchase);
            _detailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(existingDetails);
            _productRepoMock.Setup(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var service = CreateService();

            // Act
            await service.ReceivePurchaseAsync(42, 1, new List<(int, int)> { (10, 5) });

            // Assert — only the 2 new units are added.
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(1, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal("Received", purchase.Status);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_QuantityExceedingOrdered_Throws()
        {
            // Arrange
            var purchase = new Purchase { Id = 42, SupplierId = 5, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            var existingDetails = new List<PurchaseDetail>
            {
                new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, UnitPrice = 10m, ReceivedQuantity = 0 }
            };
            _purchaseRepoMock.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(purchase);
            _detailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(existingDetails);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var service = CreateService();

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() =>
                service.ReceivePurchaseAsync(42, 1, new List<(int, int)> { (10, 6) }));

            _productRepoMock.Verify(r => r.TryIncrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_DecreasingReceivedQuantity_Throws()
        {
            // Arrange
            var purchase = new Purchase { Id = 42, SupplierId = 5, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var existingDetails = new List<PurchaseDetail>
            {
                new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, UnitPrice = 10m, ReceivedQuantity = 3 }
            };
            _purchaseRepoMock.Setup(r => r.GetByIdAsync(42, It.IsAny<CancellationToken>())).ReturnsAsync(purchase);
            _detailRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync(existingDetails);
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            var service = CreateService();

            // Act & Assert
            await Assert.ThrowsAsync<ValidationException>(() =>
                service.ReceivePurchaseAsync(42, 1, new List<(int, int)> { (10, 1) }));
        }
    }
}
