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
    public class PaymentServiceTests
    {
        private readonly Mock<IPaymentRepository> _repoMock = new();
        private readonly Mock<IInvoiceRepository> _invoiceRepoMock = new();
        private readonly Mock<ICustomerOutstandingRepository> _outstandingRepoMock = new();
        private readonly Mock<ISaleRepository> _saleRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();

        private IPaymentService CreateService()
        {
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            return new PaymentService(
                _repoMock.Object,
                _invoiceRepoMock.Object,
                _outstandingRepoMock.Object,
                _saleRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object);
        }

        private void SetupHappyPath(int paymentId = 1)
        {
            var payment = new Payment
            {
                Id = paymentId,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 100m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending"
            };

            _repoMock.Setup(r => r.GetByIdAsync(paymentId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(payment);
            _repoMock.Setup(r => r.GetByIdForUpdateAsync(paymentId, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(payment);
            _repoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                     .ReturnsAsync(new List<Payment> { payment });
            _repoMock.Setup(r => r.GetBySaleAsync(10, It.IsAny<CancellationToken>()))
                     .ReturnsAsync(new List<Payment> { payment });
            _repoMock.Setup(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((Payment p, CancellationToken _) => { p.Id = paymentId; return p; });
            _repoMock.Setup(r => r.UpdateAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                     .Returns(Task.CompletedTask);
            _repoMock.Setup(r => r.DeleteAsync(paymentId, It.IsAny<CancellationToken>()))
                     .Returns(Task.CompletedTask);
            _repoMock.Setup(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync(true);
            _repoMock.Setup(r => r.TryDeletePendingAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync(true);
            _repoMock.Setup(r => r.GetPageAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync(new PagedResult<Payment> { Items = new List<Payment> { payment }, TotalCount = 1 });

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        private void SetupSalePaymentLedger(decimal balance)
        {
            _saleRepoMock.Setup(r => r.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, TotalAmount = balance, Status = "Completed" });
            _saleRepoMock.Setup(r => r.GetByIdForUpdateAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, TotalAmount = balance, Status = "Completed" });
            _invoiceRepoMock.Setup(r => r.GetBySaleIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Invoice>
                {
                    new() { Id = 20, SaleId = 10, CustomerId = 7, InvoiceNo = "INV-10", AmountDue = balance, Status = "Active" }
                });
            _outstandingRepoMock.Setup(r => r.GetBySaleIdAsync(7, 10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CustomerOutstanding>
                {
                    new() { Id = 30, CustomerId = 7, SaleId = 10, DebitAmount = balance, Balance = balance, Status = "Open" }
                });
            _invoiceRepoMock.Setup(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _outstandingRepoMock.Setup(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _repoMock.Setup(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((Payment p, CancellationToken _) => { p.Id = 1; return p; });
        }

        private void SetupPendingSalePayment()
        {
            var pending = new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };
            _repoMock.Setup(r => r.GetByIdAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(pending);
            _repoMock.Setup(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _saleRepoMock.Setup(r => r.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, Status = "Completed" });
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        }

        // ───────────────────────── CRUD Tests ─────────────────────────

        [Fact]
        public async Task GetByIdAsync_ExistingPayment_ReturnsPayment()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetByIdAsync(1);

            Assert.NotNull(result);
            Assert.Equal(1, result!.Id);
            Assert.Equal("PAY-2026-001", result.PaymentNo);
        }

        [Fact]
        public async Task GetByIdAsync_NonExistentPayment_ReturnsNull()
        {
            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                     .ReturnsAsync((Payment?)null!);
            var service = CreateService();

            var result = await service.GetByIdAsync(999);

            Assert.Null(result);
        }

        [Fact]
        public async Task GetAllAsync_ReturnsAllPayments()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetAllAsync();

            Assert.NotNull(result);
            Assert.Single(result);
        }

        [Fact]
        public async Task AddAsync_ValidPayment_ReturnsAddedPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 200m,
                Method = "Card",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending"
            };

            var result = await service.AddAsync(payment);

            Assert.NotNull(result);
            Assert.Equal(1, result.Id);
            _repoMock.Verify(r => r.AddAsync(It.Is<Payment>(p => p.Amount == 200m), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Payment), 1, "Create", null, It.IsAny<Payment>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AddAsync_AuditFailureRollsBackPaymentCreation()
        {
            SetupHappyPath();
            var service = CreateService();
            var auditFailure = new InvalidOperationException("audit persistence failed");
            _auditServiceMock.Setup(a => a.LogRequiredAsync(
                    nameof(Payment), 1, "Create", null, It.IsAny<Payment>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(auditFailure);
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 200m,
                Method = "Card",
                Status = "Pending"
            };

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddAsync(payment));

            Assert.Same(auditFailure, thrown);
            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddAsync_PendingSalePaymentWithMissingSale_RejectsBeforeRepositoryWrite()
        {
            SetupHappyPath();
            _saleRepoMock.Setup(repository => repository.GetByIdAsync(404, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Sale?)null);
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 404,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };

            var exception = await Assert.ThrowsAsync<ValidationException>(() => service.AddAsync(payment));

            Assert.Equal("Sale 404 was not found.", exception.Message);
            _repoMock.Verify(repository => repository.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddAsync_PendingSalePaymentWithMismatchedCustomer_RejectsBeforeRepositoryWrite()
        {
            SetupHappyPath();
            _saleRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, Status = "Completed" });
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 8,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };

            var exception = await Assert.ThrowsAsync<ValidationException>(() => service.AddAsync(payment));

            Assert.Equal("The payment customer does not match the sale customer.", exception.Message);
            _repoMock.Verify(repository => repository.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddAsync_PendingSalePaymentWithNonCustomerPaymentType_RejectsBeforeRepositoryWrite()
        {
            SetupHappyPath();
            _saleRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, Status = "Completed" });
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Supplier",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };

            var exception = await Assert.ThrowsAsync<ValidationException>(() => service.AddAsync(payment));

            Assert.Equal("A sale-linked payment must be a customer payment.", exception.Message);
            _repoMock.Verify(repository => repository.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddAsync_ValidPendingSalePayment_FillsCustomerFromSaleBeforeRepositoryWrite()
        {
            SetupHappyPath();
            _saleRepoMock.Setup(repository => repository.GetByIdAsync(10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, Status = "Completed" });
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };

            var result = await service.AddAsync(payment);

            Assert.Equal(7, result.CustomerId);
            _repoMock.Verify(repository => repository.AddAsync(
                It.Is<Payment>(saved => saved.PaymentType == "Customer" && saved.CustomerId == 7),
                It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_ExistingPayment_UpdatesPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var payment = new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 150m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Completed"
            };

            await service.UpdateAsync(payment);

            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.Is<Payment>(p => p.Amount == 150m), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Payment), 1, "Update", It.IsAny<Payment>(), It.IsAny<Payment>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_AuditFailureRollsBackPendingPaymentUpdate()
        {
            SetupHappyPath();
            var service = CreateService();
            var auditFailure = new InvalidOperationException("audit persistence failed");
            _auditServiceMock.Setup(a => a.LogRequiredAsync(
                    nameof(Payment), 1, "Update", It.IsAny<Payment>(), It.IsAny<Payment>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(auditFailure);
            var payment = new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 150m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending"
            };

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAsync(payment));

            Assert.Same(auditFailure, thrown);
            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_ExistingPayment_DeletesPayment()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.DeleteAsync(1);

            _repoMock.Verify(r => r.TryDeletePendingAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Payment), 1, "Delete", It.IsAny<Payment>(), null,
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_StalePendingRead_DoesNotOverwritePaymentThatWasPostedConcurrently()
        {
            SetupHappyPath();
            _repoMock.Setup(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var service = CreateService();
            var payment = new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 150m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending"
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(payment));

            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(Payment), 1, "Update", It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_StalePendingRead_DoesNotDeletePaymentThatWasPostedConcurrently()
        {
            SetupHappyPath();
            _repoMock.Setup(r => r.TryDeletePendingAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(false);
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(() => service.DeleteAsync(1));

            _repoMock.Verify(r => r.TryDeletePendingAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(r => r.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Payment), 1, "Delete", It.IsAny<object?>(), null,
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_AuditFailure_RollsBackPendingPaymentDeletion()
        {
            SetupHappyPath();
            var service = CreateService();
            var auditFailure = new InvalidOperationException("audit persistence failed");
            _auditServiceMock.Setup(a => a.LogRequiredAsync(
                    nameof(Payment), 1, "Delete", It.IsAny<Payment>(), null,
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(auditFailure);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(1));

            Assert.Same(auditFailure, thrown);
            _repoMock.Verify(r => r.GetByIdForUpdateAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(r => r.TryDeletePendingAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_TwoUsersWithSamePaymentVersion_RejectsSecondStaleEdit()
        {
            SetupHappyPath();
            var originalVersion = DateTime.UtcNow.AddMinutes(-2);
            var firstEditVersion = originalVersion.AddSeconds(1);
            var stored = new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 40m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending",
                UpdatedAt = originalVersion
            };
            _repoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .Returns(() => Task.FromResult<Payment?>(stored));
            _repoMock.Setup(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .Callback<Payment, CancellationToken>((update, _) =>
                {
                    stored = new Payment
                    {
                        Id = update.Id,
                        PaymentNo = update.PaymentNo,
                        PaymentType = update.PaymentType,
                        CustomerId = update.CustomerId,
                        Amount = update.Amount,
                        Method = update.Method,
                        PaymentDate = update.PaymentDate,
                        Status = update.Status,
                        UpdatedAt = firstEditVersion
                    };
                })
                .ReturnsAsync(true);
            var service = CreateService();

            await service.UpdateAsync(new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 70m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending",
                UpdatedAt = originalVersion
            });

            var staleEdit = await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new Payment
            {
                Id = 1,
                PaymentNo = "PAY-2026-001",
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 50m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Pending",
                UpdatedAt = originalVersion
            }));

            Assert.Contains("reload", staleEdit.Message.ToLowerInvariant());
            Assert.Equal(70m, stored.Amount);
            Assert.Equal(firstEditVersion, stored.UpdatedAt);
            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        // ───────────────────────── Query by Reference Tests ─────────────────────────

        [Fact]
        public async Task GetBySaleAsync_SaleId_ReturnsPaymentsForSale()
        {
            var cancellationToken = new CancellationToken(canceled: true);
            var payment1 = new Payment { Id = 1, SaleId = 10, Amount = 100m };
            var payment2 = new Payment { Id = 2, SaleId = 10, Amount = 50m };
            _repoMock.Setup(r => r.GetBySaleAsync(10, cancellationToken))
                     .ReturnsAsync(new List<Payment> { payment1, payment2 });
            var service = CreateService();

            var result = await service.GetBySaleAsync(10, cancellationToken);

            Assert.Equal(2, result.Count);
            Assert.All(result, p => Assert.Equal(10, p.SaleId));
            _repoMock.Verify(r => r.GetBySaleAsync(10, cancellationToken), Times.Once);
            _repoMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetByPurchaseAsync_UsesTargetedRepositoryQueryAndPropagatesCancellation()
        {
            var cancellationToken = new CancellationToken(canceled: true);
            var payment = new Payment { Id = 1, PurchaseId = 5, Amount = 100m };
            _repoMock.Setup(r => r.GetByPurchaseAsync(5, cancellationToken))
                     .ReturnsAsync(new List<Payment> { payment });
            var service = CreateService();

            var result = await service.GetByPurchaseAsync(5, cancellationToken);

            Assert.Same(payment, Assert.Single(result));
            _repoMock.Verify(r => r.GetByPurchaseAsync(5, cancellationToken), Times.Once);
            _repoMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetByCustomerAsync_UsesTargetedRepositoryQueryAndPropagatesCancellation()
        {
            var cancellationToken = new CancellationToken(canceled: true);
            var payment = new Payment { Id = 1, CustomerId = 1, Amount = 100m };
            _repoMock.Setup(r => r.GetByCustomerAsync(1, cancellationToken))
                     .ReturnsAsync(new List<Payment> { payment });
            var service = CreateService();

            var result = await service.GetByCustomerAsync(1, cancellationToken);

            Assert.Same(payment, Assert.Single(result));
            _repoMock.Verify(r => r.GetByCustomerAsync(1, cancellationToken), Times.Once);
            _repoMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetBySupplierAsync_UsesTargetedRepositoryQueryAndPropagatesCancellation()
        {
            var cancellationToken = new CancellationToken(canceled: true);
            var payment = new Payment { Id = 1, SupplierId = 1, Amount = 100m };
            _repoMock.Setup(r => r.GetBySupplierAsync(1, cancellationToken))
                     .ReturnsAsync(new List<Payment> { payment });
            var service = CreateService();

            var result = await service.GetBySupplierAsync(1, cancellationToken);

            Assert.Same(payment, Assert.Single(result));
            _repoMock.Verify(r => r.GetBySupplierAsync(1, cancellationToken), Times.Once);
            _repoMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetByDateRangeAsync_FromTo_ReturnsPaymentsInRange()
        {
            var today = DateTime.UtcNow;
            var payment1 = new Payment { Id = 1, PaymentDate = today.AddDays(-5), Amount = 100m };
            _repoMock.Setup(r => r.GetByDateRangeAsync(today.AddDays(-10), today.AddDays(-1), It.IsAny<CancellationToken>()))
                     .ReturnsAsync(new List<Payment> { payment1 });
            var service = CreateService();

            var result = await service.GetByDateRangeAsync(today.AddDays(-10), today.AddDays(-1));

            Assert.Single(result);
            Assert.Equal(1, result[0].Id);
            _repoMock.Verify(r => r.GetByDateRangeAsync(today.AddDays(-10), today.AddDays(-1), It.IsAny<CancellationToken>()), Times.Once);
        }

        // ───────────────────────── ProcessPaymentAsync Tests ─────────────────────────

        [Fact]
        public async Task ProcessPaymentAsync_ValidPayment_ReturnsProcessedPayment()
        {
            SetupHappyPath();
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 100m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Completed"
            };

            var result = await service.ProcessPaymentAsync(payment);

            Assert.NotNull(result);
            Assert.Equal(1, result.Id);
            Assert.NotNull(result.PaymentNo);
            Assert.StartsWith("PAY-", result.PaymentNo);
        }

        [Fact]
        public async Task ProcessPaymentAsync_NullPayment_ThrowsArgumentNullException()
        {
            var service = CreateService();

            await Assert.ThrowsAsync<ArgumentNullException>(() => service.ProcessPaymentAsync(null!));
        }

        [Fact]
        public async Task ProcessPaymentAsync_ZeroAmount_ThrowsValidationException()
        {
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 0m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));
        }

        [Fact]
        public async Task ProcessPaymentAsync_EmptyMethod_ThrowsValidationException()
        {
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 100m,
                Method = "",
                PaymentDate = DateTime.UtcNow
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));
        }

        [Fact]
        public async Task ProcessPaymentAsync_GeneratesPaymentNumber_WhenNotProvided()
        {
            SetupHappyPath();
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 1,
                Amount = 100m,
                Method = "Cash",
                PaymentDate = DateTime.UtcNow,
                Status = "Completed"
            };

            var result = await service.ProcessPaymentAsync(payment);

            Assert.NotNull(result.PaymentNo);
            Assert.StartsWith("PAY-", result.PaymentNo);
        }

        [Fact]
        public async Task AddAsync_SalePayment_AtomicallyAppliesToInvoiceAndSameSaleReceivable()
        {
            SetupSalePaymentLedger(100m);
            var service = CreateService();
            var payment = new Payment
            {
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Cleared"
            };

            var result = await service.AddAsync(payment);

            Assert.Equal(1, result.Id);
            Assert.Equal(7, result.CustomerId);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(20, 35m, It.IsAny<CancellationToken>()), Times.Once);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(30, 35m, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessPaymentAsync_Overpayment_RollsBackWithoutWritingPaymentOrLedgers()
        {
            SetupSalePaymentLedger(100m);
            var service = CreateService();
            var payment = new Payment { CustomerId = 7, SaleId = 10, Amount = 101m, Method = "Cash", Status = "Cleared" };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));

            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessPaymentAsync_SubCentAmount_IsRejectedBeforeTransactionOrLedgerWrites()
        {
            var service = CreateService();
            var payment = new Payment
            {
                CustomerId = 7,
                SaleId = 10,
                Amount = 1.005m,
                Method = "Cash",
                Status = "Completed"
            };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));

            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _saleRepoMock.Verify(r => r.GetByIdForUpdateAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcessPaymentAsync_InvoiceAndReceivableMismatch_RollsBackBeforeAnyWrite()
        {
            SetupSalePaymentLedger(100m);
            _outstandingRepoMock.Setup(r => r.GetBySaleIdAsync(7, 10, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<CustomerOutstanding>
                {
                    new() { Id = 30, CustomerId = 7, SaleId = 10, DebitAmount = 100m, Balance = 90m, Status = "Open" }
                });
            var service = CreateService();
            var payment = new Payment { CustomerId = 7, SaleId = 10, Amount = 20m, Method = "Cash", Status = "Cleared" };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));

            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessPaymentAsync_ConditionalInvoiceUpdateFails_RollsBackPaymentAndLedgers()
        {
            SetupSalePaymentLedger(100m);
            _invoiceRepoMock.Setup(r => r.TryApplyPaymentAsync(20, 35m, It.IsAny<CancellationToken>())).ReturnsAsync(false);
            var service = CreateService();
            var payment = new Payment { CustomerId = 7, SaleId = 10, Amount = 35m, Method = "Cash", Status = "Cleared" };

            await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(payment));

            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ProcessPaymentAsync_CancelledCallerToken_RollsBackWithoutCancellationAndPreservesOriginalFailure()
        {
            SetupSalePaymentLedger(100m);
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();
            var cancellationToken = cancellationSource.Token;
            var originalFailure = new OperationCanceledException("posting was cancelled", cancellationToken);
            var rollbackFailure = new InvalidOperationException("rollback failed");
            _saleRepoMock.Setup(r => r.GetByIdForUpdateAsync(10, cancellationToken))
                .ThrowsAsync(originalFailure);
            var service = CreateService();
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(rollbackFailure);
            var payment = new Payment { CustomerId = 7, SaleId = 10, Amount = 35m, Method = "Cash", Status = "Cleared" };

            var thrown = await Assert.ThrowsAsync<OperationCanceledException>(
                () => service.ProcessPaymentAsync(payment, cancellationToken));

            Assert.Same(originalFailure, thrown);
            Assert.Same(rollbackFailure, thrown.Data["RollbackFailure"]);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_PendingSalePayment_PostsAndReconcilesInOneTransaction()
        {
            SetupSalePaymentLedger(100m);
            var pending = new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            };
            var lockOrder = new List<string>();
            _repoMock.Setup(r => r.GetByIdForUpdateAsync(4, It.IsAny<CancellationToken>())).ReturnsAsync(pending);
            _repoMock.Setup(r => r.TryTransitionStatusAsync(4, "Pending", "Cleared", It.IsAny<CancellationToken>())).ReturnsAsync(true);
            _repoMock.Setup(r => r.UpdateAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback(() => lockOrder.Add("transaction-start"))
                .Returns(Task.CompletedTask);
            _saleRepoMock.Setup(r => r.GetByIdForUpdateAsync(10, It.IsAny<CancellationToken>()))
                .Callback(() => lockOrder.Add("sale-lock"))
                .ReturnsAsync(new Sale { Id = 10, CustomerId = 7, TotalAmount = 100m, Status = "Completed" });
            _repoMock.Setup(r => r.GetByIdForUpdateAsync(4, It.IsAny<CancellationToken>()))
                .Callback(() => lockOrder.Add("payment-lock"))
                .ReturnsAsync(pending);
            _repoMock.Setup(r => r.TryTransitionStatusAsync(4, "Pending", "Cleared", It.IsAny<CancellationToken>()))
                .Callback(() => lockOrder.Add("payment-transition"))
                .ReturnsAsync(true);

            await service.UpdateAsync(new Payment
            {
                Id = 4,
                PaymentNo = pending.PaymentNo,
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Cleared"
            });

            Assert.Equal(new[] { "transaction-start", "sale-lock", "payment-lock", "payment-transition" }, lockOrder);
            _repoMock.Verify(r => r.GetByIdAsync(4, It.IsAny<CancellationToken>()), Times.Never);
            _repoMock.Verify(r => r.TryTransitionStatusAsync(4, "Pending", "Cleared", It.IsAny<CancellationToken>()), Times.Once);
            _saleRepoMock.Verify(r => r.GetByIdForUpdateAsync(10, It.IsAny<CancellationToken>()), Times.Once);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(20, 35m, It.IsAny<CancellationToken>()), Times.Once);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(30, 35m, It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ProcessPaymentAsync_StalePendingSalePaymentVersion_RejectsPostAndDoesNotApplyLedgers()
        {
            SetupSalePaymentLedger(100m);
            var originalVersion = DateTime.UtcNow.AddMinutes(-2);
            var currentVersion = originalVersion.AddSeconds(1);
            var latestPendingPayment = new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 70m,
                Method = "Card",
                Status = "Pending",
                UpdatedAt = currentVersion
            };
            _repoMock.Setup(r => r.GetByIdForUpdateAsync(4, It.IsAny<CancellationToken>()))
                .ReturnsAsync(latestPendingPayment);
            var service = CreateService();

            var stalePost = await Assert.ThrowsAsync<ValidationException>(() => service.ProcessPaymentAsync(new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 40m,
                Method = "Card",
                Status = "Cleared",
                UpdatedAt = originalVersion
            }));

            Assert.Contains("reload", stalePost.Message.ToLowerInvariant());
            Assert.Equal(70m, latestPendingPayment.Amount);
            Assert.Equal("Pending", latestPendingPayment.Status);
            Assert.Equal(currentVersion, latestPendingPayment.UpdatedAt);
            _repoMock.Verify(r => r.GetByIdForUpdateAsync(4, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(r => r.TryTransitionStatusAsync(4, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _invoiceRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _outstandingRepoMock.Verify(r => r.TryApplyPaymentAsync(It.IsAny<int>(), It.IsAny<decimal>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_PendingSalePaymentWithMismatchedType_RejectsEditWithoutSaving()
        {
            SetupPendingSalePayment();
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Supplier",
                CustomerId = 7,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            }));

            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_PendingSalePaymentWithMismatchedCustomer_RejectsEditWithoutSaving()
        {
            SetupPendingSalePayment();
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 99,
                SaleId = 10,
                Amount = 35m,
                Method = "Cash",
                Status = "Pending"
            }));

            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_PendingSalePaymentWithMatchingCustomer_SavesEdit()
        {
            SetupPendingSalePayment();
            var service = CreateService();
            Payment? saved = null;
            _repoMock.Setup(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                .Callback<Payment, CancellationToken>((payment, _) => saved = payment)
                .ReturnsAsync(true);

            await service.UpdateAsync(new Payment
            {
                Id = 4,
                PaymentNo = "PAY-PENDING-4",
                PaymentType = "Customer",
                CustomerId = 7,
                SaleId = 10,
                Amount = 40m,
                Method = "Card",
                Status = "Pending"
            });

            Assert.NotNull(saved);
            Assert.Equal("Customer", saved.PaymentType);
            Assert.Equal(7, saved.CustomerId);
            Assert.Equal(10, saved.SaleId);
            Assert.Equal(40m, saved.Amount);
            _repoMock.Verify(r => r.TryUpdatePendingAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(Payment), 4, "Update", It.IsAny<Payment>(), It.IsAny<Payment>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AddInitialSalePaymentAsync_WithoutExistingSaleTransaction_RejectsCall()
        {
            var service = CreateService();
            var payment = new Payment { SaleId = 10, Amount = 25m, Method = "Cash", Status = "Cleared" };

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddInitialSalePaymentAsync(payment));

            _repoMock.Verify(r => r.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_PostedPayment_RejectsEdit()
        {
            SetupHappyPath();
            _repoMock.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Payment { Id = 1, SaleId = 10, Amount = 100m, Method = "Cash", Status = "Cleared" });
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(
                new Payment { Id = 1, SaleId = 10, Amount = 90m, Method = "Cash", Status = "Cleared" }));

            _repoMock.Verify(r => r.UpdateAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_PostedPayment_RejectsDelete()
        {
            SetupHappyPath();
            _repoMock.Setup(r => r.GetByIdForUpdateAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Payment { Id = 1, SaleId = 10, Amount = 100m, Method = "Cash", Status = "Completed" });
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(() => service.DeleteAsync(1));

            _repoMock.Verify(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
