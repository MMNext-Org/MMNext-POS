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
        private readonly Mock<IPurchaseReturnService> _purchaseReturnServiceMock = new();
        private readonly Mock<IProductRepository> _productRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IStockMovementService> _stockMovementMock = new();
        private readonly Mock<IInvoiceNumberGenerator> _invoiceNumberMock = new();
        private readonly Mock<IOutstandingService> _outstandingMock = new();
        private readonly Mock<IPaymentService> _paymentMock = new();
        private readonly Mock<IUserSession> _userSessionMock = new();

        public PurchaseServiceTests()
        {
            _userSessionMock.SetupGet(session => session.CurrentUser)
                .Returns(new User { Id = 77, Username = "purchase-test", FullName = "Purchase Test" });
            _userSessionMock.SetupGet(session => session.IsAuthenticated).Returns(true);
            _userSessionMock.Setup(session => session.HasRole("Admin")).Returns(true);
            _userSessionMock.Setup(session => session.HasRole("Manager")).Returns(false);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _detailRepoMock.Setup(repository => repository.GetByPurchaseIdForUpdateAsync(
                    It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns((int purchaseId, CancellationToken cancellationToken) =>
                    GetCurrentPurchaseDetailsAsync(purchaseId, cancellationToken));
        }

        private IPurchaseService CreateService()
        {
            return new PurchaseService(
                _purchaseRepoMock.Object,
                _detailRepoMock.Object,
                _purchaseReturnServiceMock.Object,
                _productRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object,
                _stockMovementMock.Object,
                _invoiceNumberMock.Object,
                _outstandingMock.Object,
                _paymentMock.Object,
                _userSessionMock.Object);
        }

        private async Task<IReadOnlyList<PurchaseDetail>> GetCurrentPurchaseDetailsAsync(
            int purchaseId,
            CancellationToken cancellationToken)
        {
            var details = await _detailRepoMock.Object.GetAllAsync(cancellationToken);
            return details.Where(detail => detail.PurchaseId == purchaseId).ToList();
        }

        [Fact]
        public async Task GetPurchaseDetailsAsync_UsesScopedRepositoryReadAndForwardsCancellation()
        {
            const int purchaseId = 92;
            var expected = new[]
            {
                new PurchaseDetail { Id = 11, PurchaseId = purchaseId },
                new PurchaseDetail { Id = 12, PurchaseId = purchaseId }
            };
            using var cancellationSource = new CancellationTokenSource();
            var cancellationToken = cancellationSource.Token;
            _detailRepoMock.Setup(repository => repository.GetByPurchaseIdAsync(purchaseId, cancellationToken))
                .ReturnsAsync(expected);

            var result = await CreateService().GetPurchaseDetailsAsync(purchaseId, cancellationToken);

            Assert.Same(expected, result);
            _detailRepoMock.Verify(repository => repository.GetByPurchaseIdAsync(purchaseId, cancellationToken), Times.Once);
            _detailRepoMock.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseReturnAsync_DelegatesToAuthoritativeServiceWithoutPassingCallerActor()
        {
            var expected = new PurchaseReturn { Id = 21, ReturnNo = "PR-21" };
            _purchaseReturnServiceMock.Setup(service => service.ReceivePurchaseReturnAsync(
                    21,
                    It.IsAny<IEnumerable<(int detailId, int receivedQuantity)>>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(expected);

            var result = await CreateService().ReceivePurchaseReturnAsync(21, receivedByUserId: 999, new[] { (detailId: 6, receivedQuantity: 2) });

            Assert.Same(expected, result);
            _purchaseReturnServiceMock.Verify(service => service.ReceivePurchaseReturnAsync(
                21,
                It.Is<IEnumerable<(int detailId, int receivedQuantity)>>(items =>
                    items.Count() == 1 && items.First().detailId == 6 && items.First().receivedQuantity == 2),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        private void SetupRequiredAuditFailure()
        {
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("required audit DB down"));
        }

        private void AssertRequiredAuditFailureRolledBack(string entityName, int entityId, string action)
        {
            _auditServiceMock.Verify(audit => audit.LogRequiredAsync(
                entityName, entityId, action, It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private void SetupHappyPath(string invoiceNo = "PUR-2026-000001")
        {
            _productRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((int id, CancellationToken _) => new Product { Id = id });
            _purchaseRepoMock.Setup(r => r.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                            .Callback<Purchase, CancellationToken>((p, _) => p.Id = 42)
                            .ReturnsAsync((Purchase p, CancellationToken _) => p);
            _detailRepoMock.Setup(r => r.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync((PurchaseDetail d, CancellationToken _) => { d.Id = 100; return d; });
            _invoiceNumberMock.Setup(n => n.NextAsync("PUR", It.IsAny<CancellationToken>()))
                              .ReturnsAsync(invoiceNo);
            _outstandingMock.Setup(o => o.AddSupplierOutstandingAsync(It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((SupplierOutstanding s, CancellationToken _) => { s.Id = 7; return s; });
            _unitOfWorkMock.Setup(r => r.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.CommitAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(r => r.RollbackAsync(It.IsAny<CancellationToken>()))
                            .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        // ───────────────────────── Existing behaviour preserved ─────────────────────────

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_HappyPath_PersistsOrderWithoutPostingInventory()
        {
            // Arrange
            SetupHappyPath();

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
            _productRepoMock.Verify(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(r => r.UpdateAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_ProductNotFound_ThrowsValidationException()
        {
            // Arrange
            _productRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((Product?)null);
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
            _productRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((int id, CancellationToken _) => new Product { Id = id });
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

        // ───────────────────────── Purchase and receipt lifecycle tests ─────────────────────────

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_AggregatesDuplicateLines_ForSameProduct()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, DiscountAmount = 1m, TaxAmount = 0.5m },
                new PurchaseDetail { ProductId = 1, Quantity = 3, UnitPrice = 10m, DiscountAmount = 2m, TaxAmount = 0.75m },
                new PurchaseDetail { ProductId = 2, Quantity = 1, UnitPrice = 7m }
            };
            // Act
            var result = await service.CreatePurchaseWithDetailsAsync(purchase, details);

            // Assert — duplicate lines are aggregated for the saved order; neither product stock nor movements are posted.
            Assert.Equal(55.25m, result.NetAmount);
            _detailRepoMock.Verify(repository => repository.AddAsync(
                It.Is<PurchaseDetail>(detail => detail.ProductId == 1 && detail.Quantity == 5
                    && detail.DiscountAmount == 3m && detail.TaxAmount == 1.25m), It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.AddAsync(
                It.Is<PurchaseDetail>(detail => detail.ProductId == 2 && detail.Quantity == 1), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_LineAndHeaderAdjustments_ReconcileNetOutstandingAndPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase
            {
                SupplierId = 5,
                PurchaseDate = DateTime.UtcNow,
                DiscountAmount = 3m,
                TaxAmount = 4m,
                PaidAmount = 5m
            };
            var details = new[]
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m, DiscountAmount = 2m, TaxAmount = 1m }
            };

            var result = await service.CreatePurchaseWithDetailsAsync(purchase, details);

            Assert.Equal(20m, result.TotalAmount);
            Assert.Equal(20m, result.NetAmount);
            _outstandingMock.Verify(outstanding => outstanding.AddSupplierOutstandingAsync(
                It.Is<SupplierOutstanding>(row => row.PurchaseId == 42 && row.CreditAmount == 15m && row.Balance == 15m),
                It.IsAny<CancellationToken>()), Times.Once);
            _paymentMock.Verify(payment => payment.AddAsync(
                It.Is<Payment>(row => row.PurchaseId == 42 && row.Amount == 5m),
                It.IsAny<CancellationToken>()), Times.Once);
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
            SetupHappyPath(invoiceNo: "PUR-2026-000001");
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
        public async Task CreatePurchaseWithDetailsAsync_UnpaidPurchase_DoesNotCreateCompletedPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 0m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            _paymentMock.Verify(payment => payment.AddAsync(
                It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_PartiallyPaid_CreatesPaymentForPaidAmount()
        {
            SetupHappyPath();
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 25m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            _paymentMock.Verify(payment => payment.AddAsync(
                It.Is<Payment>(createdPayment =>
                    createdPayment.Amount == 25m &&
                    createdPayment.Status == "Completed" &&
                    createdPayment.PaymentType == "Supplier" &&
                    createdPayment.PurchaseId == 42 &&
                    createdPayment.SupplierId == 5),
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
            _paymentMock.Verify(payment => payment.AddAsync(
                It.Is<Payment>(createdPayment =>
                    createdPayment.Amount == 100m &&
                    createdPayment.Status == "Completed" &&
                    createdPayment.PaymentType == "Supplier" &&
                    createdPayment.PurchaseId == 42 &&
                    createdPayment.SupplierId == 5),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_PaidAmountExceedsNetAmount_ThrowsValidationExceptionBeforePersistence()
        {
            SetupHappyPath();
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = 150m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));

            Assert.Equal(100m, purchase.NetAmount);
            Assert.Equal(150m, purchase.PaidAmount);
            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(outstanding => outstanding.AddSupplierOutstandingAsync(
                It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentMock.Verify(payment => payment.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_NegativePaidAmount_ThrowsValidationExceptionBeforePersistence()
        {
            SetupHappyPath();
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, PaidAmount = -5m };
            var details = new List<PurchaseDetail>
            {
                new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 50m }
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.CreatePurchaseWithDetailsAsync(purchase, details));

            Assert.Equal(100m, purchase.NetAmount);
            Assert.Equal(-5m, purchase.PaidAmount);
            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingMock.Verify(outstanding => outstanding.AddSupplierOutstandingAsync(
                It.IsAny<SupplierOutstanding>(), It.IsAny<CancellationToken>()), Times.Never);
            _paymentMock.Verify(payment => payment.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_UsesRequiredAuditAndCurrentActor()
        {
            SetupHappyPath();
            _userSessionMock.Setup(session => session.HasRole("Admin")).Returns(false);
            _userSessionMock.Setup(session => session.HasRole("Manager")).Returns(true);
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var details = new List<PurchaseDetail> { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } };

            await service.CreatePurchaseWithDetailsAsync(purchase, details);

            _auditServiceMock.Verify(audit => audit.LogRequiredAsync(
                nameof(Purchase), 42, "Create", null, It.IsAny<object>(), 77, "purchase-test",
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Equal(77, purchase.CreatedByUserId);
            Assert.Equal(77, purchase.CreatedBy);
            Assert.Equal(77, purchase.UpdatedBy);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_RequiredAuditFailure_RollsBackOrder()
        {
            SetupHappyPath();
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("required audit DB down"));

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CreatePurchaseWithDetailsAsync(
                new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow },
                new[] { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } }));

            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("header-discount")]
        [InlineData("header-tax")]
        [InlineData("line-discount")]
        [InlineData("line-tax")]
        public async Task CreatePurchaseWithDetailsAsync_NegativeDiscountOrTax_IsRejectedBeforePersistence(string adjustment)
        {
            SetupHappyPath();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var detail = new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m };
            switch (adjustment)
            {
                case "header-discount": purchase.DiscountAmount = -1m; break;
                case "header-tax": purchase.TaxAmount = -1m; break;
                case "line-discount": detail.DiscountAmount = -1m; break;
                case "line-tax": detail.TaxAmount = -1m; break;
            }

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseWithDetailsAsync(purchase, new[] { detail }));

            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_LineDiscountAboveGross_IsRejectedEvenWhenTaxOffsetsIt()
        {
            SetupHappyPath();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };
            var detail = new PurchaseDetail
            {
                ProductId = 1,
                Quantity = 1,
                UnitPrice = 10m,
                DiscountAmount = 20m,
                TaxAmount = 15m
            };

            await Assert.ThrowsAsync<ValidationException>(() =>
                CreateService().CreatePurchaseWithDetailsAsync(purchase, new[] { detail }));

            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_HeaderDiscountAbovePreDiscountAmount_IsRejectedEvenWhenHeaderTaxOffsetsIt()
        {
            SetupHappyPath();
            var purchase = new Purchase
            {
                SupplierId = 5,
                PurchaseDate = DateTime.UtcNow,
                DiscountAmount = 11m,
                TaxAmount = 100m
            };
            var detail = new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m };

            await Assert.ThrowsAsync<ValidationException>(() =>
                CreateService().CreatePurchaseWithDetailsAsync(purchase, new[] { detail }));

            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData("Hold")]
        [InlineData("Returned")]
        [InlineData("Cancelled")]
        [InlineData("PartiallyReceived")]
        [InlineData("Received")]
        public async Task CreatePurchaseWithDetailsAsync_NonActiveInitialStatus_IsRejected(string status)
        {
            SetupHappyPath();

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseWithDetailsAsync(
                new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow, Status = status },
                new[] { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } }));

            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public async Task CreatePurchaseWithDetailsAsync_RequiresAuthenticatedAdminOrManager(bool authenticated, bool admin)
        {
            SetupHappyPath();
            _userSessionMock.SetupGet(session => session.IsAuthenticated).Returns(authenticated);
            _userSessionMock.Setup(session => session.HasRole("Admin")).Returns(admin);
            _userSessionMock.Setup(session => session.HasRole("Manager")).Returns(false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().CreatePurchaseWithDetailsAsync(
                new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow },
                new[] { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 10m } }));

            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _purchaseRepoMock.Verify(repository => repository.AddAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public async Task ReceivePurchaseAsync_RequiresAuthenticatedAdminOrManager(bool authenticated, bool admin)
        {
            _userSessionMock.SetupGet(session => session.IsAuthenticated).Returns(authenticated);
            _userSessionMock.Setup(session => session.HasRole("Admin")).Returns(admin);
            _userSessionMock.Setup(session => session.HasRole("Manager")).Returns(false);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                CreateService().ReceivePurchaseAsync(42, 999, new[] { (10, 1) }));

            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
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
            _purchaseRepoMock.Setup(r => r.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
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
            // Required audit is inside the transaction
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Purchase), 42, "Receive", null, It.IsAny<object>(),
                77, "purchase-test", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(r => r.TryIncrementStockAsync(1, 5, 77, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_ReversedRequest_UpdatesProductsInAscendingIdOrder()
        {
            SetupHappyPath();
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            var details = new List<PurchaseDetail>
            {
                new() { Id = 20, PurchaseId = 42, ProductId = 2, Quantity = 2, UnitPrice = 5m },
                new() { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 2, UnitPrice = 5m }
            };
            var stockWriteOrder = new List<int>();
            IReadOnlyList<PurchaseDetail>? movementDetails = null;
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(details);
            _productRepoMock.Setup(repository => repository.TryIncrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<int, int, int, string, CancellationToken>((productId, _, _, _, _) => stockWriteOrder.Add(productId))
                .ReturnsAsync(true);
            _stockMovementMock.Setup(movement => movement.AddPurchaseMovementAsync(
                    It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .Callback<Purchase, IReadOnlyList<PurchaseDetail>, int?, CancellationToken>((_, lines, _, _) => movementDetails = lines)
                .ReturnsAsync(new StockMovement { Id = 201 });

            await CreateService().ReceivePurchaseAsync(42, 999, new[] { (20, 2), (10, 2) });

            Assert.Equal(new[] { 1, 2 }, stockWriteOrder);
            Assert.Equal(new[] { 1, 2 }, movementDetails!.Select(detail => detail.ProductId));
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                1, 2, 77, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                2, 2, 77, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_ReplayedPartialTarget_DoesNotIncrementStockOrWriteMovementAgain()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var detail = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 5,
                ReceivedQuantity = 3
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { detail });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var result = await CreateService().ReceivePurchaseAsync(42, 1, new[] { (10, 3) });

            Assert.Equal("PartiallyReceived", result.Status);
            Assert.Equal(3, detail.ReceivedQuantity);
            _purchaseRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogRequiredAsync(
                nameof(Purchase), 42, "Receive", null, It.IsAny<object>(), null, null, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_AdvancingPartialTarget_IncrementsAndRecordsOnlyNewQuantity()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var detail = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 5,
                ReceivedQuantity = 3,
                UnitPrice = 10m
            };
            IReadOnlyList<PurchaseDetail>? movementDetails = null;
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { detail });
            _detailRepoMock.Setup(repository => repository.UpdateAsync(detail, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.TryIncrementStockAsync(
                    1, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _stockMovementMock.Setup(movement => movement.AddPurchaseMovementAsync(
                    It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .Callback<Purchase, IReadOnlyList<PurchaseDetail>, int?, CancellationToken>((_, lines, _, _) => movementDetails = lines)
                .ReturnsAsync(new StockMovement { Id = 201 });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var result = await CreateService().ReceivePurchaseAsync(42, 1, new[] { (10, 5) });

            Assert.Equal("Received", result.Status);
            Assert.Equal(5, detail.ReceivedQuantity);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                1, 2, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            var movedLine = Assert.Single(movementDetails!);
            Assert.Equal(2, movedLine.Quantity);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData(2)]
        [InlineData(6)]
        public async Task ReceivePurchaseAsync_InvalidCumulativeQuantity_RejectsAndRollsBack(int requestedQuantity)
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "PartiallyReceived" };
            var detail = new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, ReceivedQuantity = 3 };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { detail });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().ReceivePurchaseAsync(42, 1, new[] { (10, requestedQuantity) }));

            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_RequiredAuditFailure_RollsBackReceipt()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            var detail = new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, ReceivedQuantity = 0 };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { detail });
            _detailRepoMock.Setup(repository => repository.UpdateAsync(detail, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.TryIncrementStockAsync(
                    1, 3, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _stockMovementMock.Setup(movement => movement.AddPurchaseMovementAsync(
                    It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StockMovement { Id = 201 });
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("required audit DB down"));
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateService().ReceivePurchaseAsync(42, 1, new[] { (10, 3) }));

            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                1, 3, It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Hold")]
        [InlineData("Returned")]
        [InlineData("Cancelled")]
        [InlineData("Received")]
        public async Task ReceivePurchaseAsync_IneligibleStatus_RejectsBeforeLoadingDetails(string status)
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = status };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                CreateService().ReceivePurchaseAsync(42, 7, Array.Empty<(int, int)>()));

            _detailRepoMock.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_ReceivedPurchase_PreservesStockHistory()
        {
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Purchase { Id = 42, Status = "PartiallyReceived" });
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail>
                {
                    new PurchaseDetail { Id = 10, PurchaseId = 42, Quantity = 5, ReceivedQuantity = 2 }
                });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().DeleteAsync(42));

            _purchaseRepoMock.Verify(repository => repository.DeleteAsync(42, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_SupplierOutstandingLinkedToPurchase_PreservesFinancialHistory()
        {
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Purchase { Id = 42, Status = "Active" });
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _outstandingMock.Setup(service => service.GetAllSupplierOutstandingAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SupplierOutstanding> { new() { Id = 7, PurchaseId = 42 } });
            _paymentMock.Setup(service => service.GetByPurchaseAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Payment>());
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().DeleteAsync(42));

            _purchaseRepoMock.Verify(repository => repository.DeleteAsync(42, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_PaymentLinkedToPurchase_PreservesFinancialHistory()
        {
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Purchase { Id = 42, Status = "Active" });
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _outstandingMock.Setup(service => service.GetAllSupplierOutstandingAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SupplierOutstanding>());
            _paymentMock.Setup(service => service.GetByPurchaseAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Payment> { new() { Id = 8, PurchaseId = 42 } });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().DeleteAsync(42));

            _purchaseRepoMock.Verify(repository => repository.DeleteAsync(42, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_FinancialTermChange_IsRejectedBeforePersistence()
        {
            var existing = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                PurchaseDate = new DateTime(2026, 11, 30),
                TotalAmount = 20m,
                NetAmount = 20m
            };
            var updated = new Purchase
            {
                Id = 42,
                SupplierId = 6,
                PurchaseDate = existing.PurchaseDate,
                TotalAmount = 30m,
                NetAmount = 30m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().UpdateAsync(updated));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                nameof(Purchase), 42, "Update", It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdatePurchaseWithDetailsAsync_FinancialTotalChange_IsRejectedWithoutReplacingLines()
        {
            var existingPurchase = new Purchase { Id = 42, SupplierId = 5, TotalAmount = 20m, NetAmount = 20m, Status = "Active" };
            var existingDetail = new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 2, UnitPrice = 10m };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingPurchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { existingDetail });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().UpdatePurchaseWithDetailsAsync(
                existingPurchase, new[] { new PurchaseDetail { ProductId = 1, Quantity = 3, UnitPrice = 10m } }));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdatePurchaseWithDetailsAsync_UpdatesOrderLinesWithoutPostingStock()
        {
            var existingPurchase = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                InvoiceNo = "PUR-2026-000001",
                Status = "Active",
                TotalAmount = 20m,
                DiscountAmount = 2m,
                TaxAmount = 1m,
                NetAmount = 19m
            };
            var existingDetail = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 2,
                UnitPrice = 10m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingPurchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { existingDetail });
            _detailRepoMock.Setup(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseDetail detail, CancellationToken _) => detail);
            _productRepoMock.Setup(repository => repository.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 1 });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var result = await CreateService().UpdatePurchaseWithDetailsAsync(existingPurchase,
                new[] { new PurchaseDetail { ProductId = 1, Quantity = 4, UnitPrice = 5m, DiscountAmount = 1m, TaxAmount = 1m } });

            Assert.Equal(20m, result.TotalAmount);
            Assert.Equal(19m, result.NetAmount);
            _detailRepoMock.Verify(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.AddAsync(
                It.Is<PurchaseDetail>(detail => detail.PurchaseId == 42 && detail.Quantity == 4
                    && detail.ReceivedQuantity == 0 && detail.DiscountAmount == 1m && detail.TaxAmount == 1m
                    && detail.LineTotal == 20m), It.IsAny<CancellationToken>()), Times.Once);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovementMock.Verify(movement => movement.AddPurchaseMovementAsync(
                It.IsAny<Purchase>(), It.IsAny<IReadOnlyList<PurchaseDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdatePurchaseWithDetailsAsync_RejectsReceivedLinesWithoutDeletingThem()
        {
            var purchase = new Purchase { Id = 42, Status = "PartiallyReceived" };
            var receivedDetail = new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 5, ReceivedQuantity = 2 };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { receivedDetail });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().UpdatePurchaseWithDetailsAsync(
                purchase, new[] { new PurchaseDetail { ProductId = 1, Quantity = 5, UnitPrice = 10m } }));

            _detailRepoMock.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _productRepoMock.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_CancelledRequest_RollsBackWithoutCancellationAndPreservesOriginalFailure()
        {
            using var cancellationSource = new CancellationTokenSource();
            var originalFailure = new OperationCanceledException(cancellationSource.Token);
            var rollbackFailure = new InvalidOperationException("Rollback failed.");
            CancellationToken rollbackToken = default;

            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => cancellationSource.Cancel())
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.GetByIdAsync(
                    It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.FromException<Product?>(originalFailure));
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    rollbackToken = token;
                    return Task.FromException(rollbackFailure);
                });

            var failure = await Assert.ThrowsAsync<OperationCanceledException>(() => CreateService().CreatePurchaseWithDetailsAsync(
                new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow },
                new[] { new PurchaseDetail { ProductId = 1, Quantity = 1, UnitPrice = 5m } },
                cancellationSource.Token));

            Assert.Same(originalFailure, failure);
            Assert.Equal(CancellationToken.None, rollbackToken);
            Assert.Same(rollbackFailure, failure.Data["RollbackFailure"]);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseAsync_CancelledRequest_RollsBackWithoutCancellationAndPreservesOriginalFailure()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            var detail = new PurchaseDetail { Id = 10, PurchaseId = 42, ProductId = 1, Quantity = 1 };
            using var cancellationSource = new CancellationTokenSource();
            var originalFailure = new OperationCanceledException(cancellationSource.Token);
            var rollbackFailure = new InvalidOperationException("Rollback failed.");
            CancellationToken rollbackToken = default;

            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => cancellationSource.Cancel())
                .Returns(Task.CompletedTask);
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(purchase.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { detail });
            _detailRepoMock.Setup(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.TryIncrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.FromException<bool>(originalFailure));
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    rollbackToken = token;
                    return Task.FromException(rollbackFailure);
                });

            var failure = await Assert.ThrowsAsync<OperationCanceledException>(() => CreateService().ReceivePurchaseAsync(
                purchase.Id, 1, new[] { (detail.Id, 1) }, cancellationSource.Token));

            Assert.Same(originalFailure, failure);
            Assert.Equal(CancellationToken.None, rollbackToken);
            Assert.Same(rollbackFailure, failure.Data["RollbackFailure"]);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseWithDetailsAsync_EmptyDetails_ThrowsValidationException()
        {
            var service = CreateService();
            var purchase = new Purchase { SupplierId = 5, PurchaseDate = DateTime.UtcNow };

            await Assert.ThrowsAsync<ValidationException>(() =>
                service.CreatePurchaseWithDetailsAsync(purchase, Array.Empty<PurchaseDetail>()));
        }

        [Fact]
        public async Task UpdateAsync_StaleActiveEdit_CannotOverwriteReceiptStatus()
        {
            var current = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                Status = "PartiallyReceived",
                PurchaseDate = new DateTime(2026, 11, 30),
                TotalAmount = 20m,
                NetAmount = 20m
            };
            var stale = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                Status = "Active",
                PurchaseDate = current.PurchaseDate,
                TotalAmount = 20m,
                NetAmount = 20m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(current);
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().UpdateAsync(stale));

            _purchaseRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<Purchase>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Hold")]
        [InlineData("Release")]
        [InlineData("Cancel")]
        public async Task PurchaseLifecycleTransition_LocksParentAndUsesTransaction(string action)
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = action == "Release" ? "Hold" : "Active" };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            switch (action)
            {
                case "Hold": await service.HoldPurchaseAsync(42, 1); break;
                case "Release": await service.ReleasePurchaseAsync(42, 1); break;
                case "Cancel": await service.CancelPurchaseAsync(42, 1); break;
            }

            _purchaseRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(audit => audit.LogRequiredAsync(
                nameof(Purchase), 42, action, null, purchase, 77, "purchase-test", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                nameof(Purchase), 42, action, It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            Assert.Equal(77, purchase.UpdatedBy);
        }

        [Fact]
        public async Task HoldPurchaseAsync_RequiredAuditFailure_RollsBackStatusChange()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("required audit DB down"));
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().HoldPurchaseAsync(42, 999));

            Assert.Equal("Hold", purchase.Status);
            Assert.Equal(77, purchase.UpdatedBy);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_RequiredAuditFailure_RollsBackPurchaseUpdate()
        {
            var existing = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                Status = "Active",
                PurchaseDate = new DateTime(2026, 11, 30),
                TotalAmount = 10m,
                NetAmount = 10m
            };
            var updated = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                Status = "Active",
                PurchaseDate = existing.PurchaseDate,
                TotalAmount = 10m,
                NetAmount = 10m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(updated, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetByPurchaseIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().UpdateAsync(updated));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(updated, It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(Purchase), 42, "Update");
        }

        [Fact]
        public async Task DeleteAsync_RequiredAuditFailure_RollsBackPurchaseDelete()
        {
            var existing = new Purchase { Id = 42, Status = "Active" };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            _purchaseRepoMock.Setup(repository => repository.DeleteAsync(42, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetByPurchaseIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _outstandingMock.Setup(service => service.GetAllSupplierOutstandingAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SupplierOutstanding>());
            _paymentMock.Setup(service => service.GetByPurchaseAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Payment>());
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().DeleteAsync(42));

            _purchaseRepoMock.Verify(repository => repository.DeleteAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(Purchase), 42, "Delete");
        }

        [Fact]
        public async Task AddPurchaseDetailAsync_RequiredAuditFailure_RollsBackDetailAdd()
        {
            var purchase = new Purchase { Id = 42, Status = "Active", TotalAmount = 10m, NetAmount = 10m };
            var existing = new PurchaseDetail
            {
                Id = 9,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 1,
                UnitPrice = 10m,
                LineTotal = 10m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { existing });
            _detailRepoMock.Setup(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseDetail detail, CancellationToken _) =>
                {
                    detail.Id = 101;
                    return detail;
                });
            _productRepoMock.Setup(repository => repository.GetByIdAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 2 });
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().AddPurchaseDetailAsync(new PurchaseDetail
            {
                PurchaseId = 42,
                ProductId = 2,
                Quantity = 1,
                UnitPrice = 0m
            }));

            _detailRepoMock.Verify(repository => repository.AddAsync(
                It.Is<PurchaseDetail>(detail => detail.PurchaseId == 42 && detail.ProductId == 2),
                It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(PurchaseDetail), 101, "Create");
        }

        [Fact]
        public async Task UpdatePurchaseDetailAsync_RequiredAuditFailure_RollsBackDetailUpdate()
        {
            var purchase = new Purchase { Id = 42, Status = "Active", TotalAmount = 10m, NetAmount = 10m };
            var existing = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 1,
                UnitPrice = 10m,
                LineTotal = 10m
            };
            _detailRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { existing });
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _productRepoMock.Setup(repository => repository.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 1 });
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().UpdatePurchaseDetailAsync(existing));

            _detailRepoMock.Verify(repository => repository.UpdateAsync(
                It.Is<PurchaseDetail>(detail => detail.Id == 10 && detail.PurchaseId == 42),
                It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(PurchaseDetail), 10, "Update");
        }

        [Fact]
        public async Task DeletePurchaseDetailAsync_RequiredAuditFailure_RollsBackDetailDelete()
        {
            var purchase = new Purchase { Id = 42, Status = "Active", TotalAmount = 10m, NetAmount = 10m };
            var zeroValueLine = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 1,
                UnitPrice = 0m
            };
            var remainingLine = new PurchaseDetail
            {
                Id = 11,
                PurchaseId = 42,
                ProductId = 2,
                Quantity = 1,
                UnitPrice = 10m,
                LineTotal = 10m
            };
            _detailRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(zeroValueLine);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { zeroValueLine, remainingLine });
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().DeletePurchaseDetailAsync(10));

            _detailRepoMock.Verify(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(PurchaseDetail), 10, "Delete");
        }

        [Fact]
        public async Task UpdatePurchaseWithDetailsAsync_RequiredAuditFailure_RollsBackOrderAndLines()
        {
            var purchase = new Purchase
            {
                Id = 42,
                SupplierId = 5,
                Status = "Active",
                PurchaseDate = new DateTime(2026, 11, 30),
                TotalAmount = 20m,
                NetAmount = 20m
            };
            var existingLine = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 2,
                UnitPrice = 10m,
                LineTotal = 20m
            };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { existingLine });
            _detailRepoMock.Setup(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _detailRepoMock.Setup(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseDetail detail, CancellationToken _) => detail);
            _productRepoMock.Setup(repository => repository.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 1 });
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().UpdatePurchaseWithDetailsAsync(
                purchase, new[] { new PurchaseDetail { ProductId = 1, Quantity = 2, UnitPrice = 10m } }));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.AddAsync(
                It.Is<PurchaseDetail>(detail => detail.PurchaseId == 42 && detail.ProductId == 1),
                It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(Purchase), 42, "Update");
        }

        [Fact]
        public async Task ReleasePurchaseAsync_RequiredAuditFailure_RollsBackStatusChange()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Hold" };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().ReleasePurchaseAsync(42, 999));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(Purchase), 42, "Release");
        }

        [Fact]
        public async Task CancelPurchaseAsync_RequiredAuditFailure_RollsBackStatusChange()
        {
            var purchase = new Purchase { Id = 42, InvoiceNo = "PUR-2026-000001", Status = "Active" };
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _purchaseRepoMock.Setup(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            SetupRequiredAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelPurchaseAsync(42, 999));

            _purchaseRepoMock.Verify(repository => repository.UpdateAsync(purchase, It.IsAny<CancellationToken>()), Times.Once);
            AssertRequiredAuditFailureRolledBack(nameof(Purchase), 42, "Cancel");
        }

        [Theory]
        [InlineData("update")]
        [InlineData("delete")]
        public async Task DirectPurchaseDetailMutation_ReceivedHistoryCannotBeChangedOrErased(string action)
        {
            var purchase = new Purchase { Id = 42, Status = "Active", TotalAmount = 50m, NetAmount = 50m };
            var existing = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 5,
                ReceivedQuantity = 2,
                UnitPrice = 10m,
                LineTotal = 50m
            };
            _detailRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { existing });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            if (action == "update")
            {
                await Assert.ThrowsAsync<ValidationException>(() => service.UpdatePurchaseDetailAsync(existing));
            }
            else
            {
                await Assert.ThrowsAsync<ValidationException>(() => service.DeletePurchaseDetailAsync(10));
            }

            _purchaseRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData("update")]
        [InlineData("delete")]
        public async Task DirectPurchaseDetailMutation_UsesCurrentLockedRowsAfterStaleInitialRead(string action)
        {
            var purchase = new Purchase { Id = 42, Status = "Active", TotalAmount = 50m, NetAmount = 50m };
            var staleDetail = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 5,
                ReceivedQuantity = 0,
                UnitPrice = 10m,
                LineTotal = 50m
            };
            var currentDetail = new PurchaseDetail
            {
                Id = 10,
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 5,
                ReceivedQuantity = 2,
                UnitPrice = 10m,
                LineTotal = 50m
            };
            _detailRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(staleDetail);
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            _detailRepoMock.Setup(repository => repository.GetByPurchaseIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<PurchaseDetail> { currentDetail });
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = CreateService();
            if (action == "update")
            {
                await Assert.ThrowsAsync<ValidationException>(() => service.UpdatePurchaseDetailAsync(staleDetail));
            }
            else
            {
                await Assert.ThrowsAsync<ValidationException>(() => service.DeletePurchaseDetailAsync(10));
            }

            _detailRepoMock.Verify(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()), Times.Once);
            _purchaseRepoMock.Verify(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.GetByPurchaseIdForUpdateAsync(42, It.IsAny<CancellationToken>()), Times.Once);
            _detailRepoMock.Verify(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _detailRepoMock.Verify(repository => repository.DeleteAsync(10, It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddPurchaseDetailAsync_RejectsCallerSuppliedReceivedQuantity()
        {
            _purchaseRepoMock.Setup(repository => repository.GetByIdForUpdateAsync(42, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Purchase { Id = 42, Status = "Active" });
            _detailRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseDetail>());
            _unitOfWorkMock.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().AddPurchaseDetailAsync(new PurchaseDetail
            {
                PurchaseId = 42,
                ProductId = 1,
                Quantity = 1,
                UnitPrice = 10m,
                ReceivedQuantity = 1
            }));

            _detailRepoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }
    }
}
