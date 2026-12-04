using System;
using System.Collections.Generic;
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
    public class SerialNumberServiceTests
    {
        private readonly Mock<ISerialNumberRepository> _serialNumberRepoMock = new();
        private readonly Mock<ISerialBatchRepository> _batchRepoMock = new();
        private readonly Mock<ISerialTrackingRepository> _trackingRepoMock = new();
        private readonly Mock<ISaleDetailRepository> _saleDetailRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();

        private ISerialNumberService CreateService()
        {
            _unitOfWorkMock.SetupGet(unitOfWork => unitOfWork.SaleDetails).Returns(_saleDetailRepoMock.Object);
            return new SerialNumberService(
                _serialNumberRepoMock.Object,
                _batchRepoMock.Object,
                _trackingRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object);
        }

        private void SetupHappyPath()
        {
            _serialNumberRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SerialNumber s, CancellationToken _) => { s.Id = 1; return s; });
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialNumber { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Available, LocationId = 1 });
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberForUpdateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialNumber { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Available, LocationId = 1 });
            _serialNumberRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SerialNumber> { new() { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Available, LocationId = 1 } });
            _serialNumberRepoMock.Setup(r => r.GetByProductIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SerialNumber> { new() { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Available, LocationId = 1 } });
            _serialNumberRepoMock.Setup(r => r.GetAvailableByProductIdAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<SerialNumber> { new() { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Available, LocationId = 1 } });
            _trackingRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialTracking());
            _trackingRepoMock.Setup(r => r.CountCurrentSaleAssignmentsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(0);
            _saleDetailRepoMock.Setup(r => r.GetByIdForSaleForUpdateAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int saleId, int saleDetailId, CancellationToken _) => new SaleDetail
                {
                    Id = saleDetailId,
                    SaleId = saleId,
                    ProductId = 1,
                    Quantity = 1
                });
            _batchRepoMock.Setup(r => r.GetByBatchNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialBatch { Id = 1, BatchNumber = "BATCH-001", ProductId = 1 });
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        // Helper to override GetBySerialNumberAsync for sold status
        private void SetupSerialAsSold()
        {
            _serialNumberRepoMock.Invocations.Clear(); // Reset to avoid conflicts
            _serialNumberRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SerialNumber s, CancellationToken _) => { s.Id = 1; return s; });
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialNumber { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Sold, LocationId = 1 });
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberForUpdateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialNumber { Id = 1, SerialNumberValue = "SN-0001-2026-000001", ProductId = 1, Status = SerialStatus.Sold, LocationId = 1 });
            _serialNumberRepoMock.Setup(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _trackingRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialTracking());
            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task GenerateSerialAsync_ValidInputs_CreatesSerialNumber()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GenerateSerialAsync(1, 1);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(1, result.Id);
            _serialNumberRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetBySerialNumberAsync_ExistingSerial_ReturnsSerial()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GetBySerialNumberAsync("SN-0001-2026-000001");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("SN-0001-2026-000001", result.SerialNumberValue);
        }

        [Fact]
        public async Task GetBySerialNumberAsync_NonExistentSerial_ReturnsNull()
        {
            // Arrange
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SerialNumber?)null);
            var service = CreateService();

            // Act
            var result = await service.GetBySerialNumberAsync("INVALID");

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task GetByProductIdAsync_ValidProductId_ReturnsSerials()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GetByProductIdAsync(1);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
        }

        [Fact]
        public async Task GetAvailableByProductAsync_ValidProductAndLocation_ReturnsAvailableSerials()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GetAvailableByProductAsync(1, 1);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
        }

        [Fact]
        public async Task AssignToSaleAsync_ValidSerial_AssignsSerial()
        {
            // Arrange
            SetupHappyPath();
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();
            var serialNumber = "SN-0001-2026-000001";

            // Act
            var result = await service.AssignToSaleAsync(serialNumber, 1, 1, 1);

            // Assert
            Assert.NotNull(result);
            _serialNumberRepoMock.Verify(r => r.GetBySerialNumberForUpdateAsync(serialNumber, It.IsAny<CancellationToken>()), Times.Once);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(
                It.Is<SerialTracking>(tracking => tracking.SaleDetailId == 1 && tracking.ReferenceId == 1 && tracking.ReferenceType == "Sale"),
                It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AssignToSaleAsync_SaleDetailAlreadyAtQuantity_RejectsBeforeWrites()
        {
            SetupHappyPath();
            _trackingRepoMock.Setup(r => r.CountCurrentSaleAssignmentsAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(1);
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AssignToSaleAsync("SN-0001-2026-000001", saleId: 1, saleDetailId: 1, userId: 1));

            Assert.Contains("has reached its serial assignment limit of 1", exception.Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Never);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_ReturnedSerialCanBeResold()
        {
            SetupHappyPath();
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberForUpdateAsync("SN-0001-2026-000001", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SerialNumber
                {
                    Id = 1,
                    SerialNumberValue = "SN-0001-2026-000001",
                    ProductId = 1,
                    Status = SerialStatus.Returned,
                    LocationId = 1
                });
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();

            var result = await service.AssignToSaleAsync("SN-0001-2026-000001", saleId: 1, saleDetailId: 1, userId: 1);

            Assert.Equal(SerialStatus.Sold, result.Status);
            _trackingRepoMock.Verify(r => r.CountCurrentSaleAssignmentsAsync(1, 1, It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(
                It.Is<SerialTracking>(tracking => tracking.SaleDetailId == 1 && tracking.ReferenceId == 1 && tracking.ReferenceType == "Sale"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_SaleDetailDoesNotBelongToSale_RejectsAssignment()
        {
            SetupHappyPath();
            _saleDetailRepoMock.Setup(r => r.GetByIdForSaleForUpdateAsync(2, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync((SaleDetail?)null);
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AssignToSaleAsync("SN-0001-2026-000001", saleId: 2, saleDetailId: 1, userId: 1));

            Assert.Contains("Sale detail 1 was not found for sale 2", exception.Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Never);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_SaleDetailProductDoesNotMatchSerial_RejectsAssignment()
        {
            SetupHappyPath();
            _saleDetailRepoMock.Setup(r => r.GetByIdForSaleForUpdateAsync(1, 1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaleDetail { Id = 1, SaleId = 1, ProductId = 2 });
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AssignToSaleAsync("SN-0001-2026-000001", saleId: 1, saleDetailId: 1, userId: 1));

            Assert.Contains("does not match serial product 1", exception.Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Never);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_TrackingWriteFails_RollsBackSerialUpdate()
        {
            SetupHappyPath();
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _trackingRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Tracking write failed."));
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AssignToSaleAsync("SN-0001-2026-000001", 1, 1, 1));

            Assert.Equal("Tracking write failed.", exception.Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_AuditWriteFails_RollsBackSerialAndTrackingWrites()
        {
            SetupHappyPath();
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Audit write failed."));
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.AssignToSaleAsync("SN-0001-2026-000001", 1, 1, 1));

            Assert.Equal("Audit write failed.", exception.Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task AssignToSaleAsync_SerialNotFound_ThrowsInvalidOperationException()
        {
            // Arrange
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberForUpdateAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SerialNumber?)null);
            var service = CreateService();

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AssignToSaleAsync("INVALID", 1, 1, 1));
        }

        [Fact]
        public async Task ReturnAsync_ValidSerial_ReturnsSerialAndCommitsReturnWrites()
        {
            // Arrange
            SetupSerialAsSold(); // Only use the sold setup, not the happy path
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            var service = CreateService();
            var serialNumber = "SN-0001-2026-000001";

            // Act
            var result = await service.ReturnAsync(serialNumber, 1, 1, "Customer return");

            // Assert
            Assert.Equal(SerialStatus.Returned, result.Status);
            _serialNumberRepoMock.Verify(r => r.GetBySerialNumberForUpdateAsync(serialNumber, It.IsAny<CancellationToken>()), Times.Once);
            _serialNumberRepoMock.Verify(r => r.GetBySerialNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.Is<SerialNumber>(serial => serial.Status == SerialStatus.Returned), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.Is<SerialTracking>(tracking =>
                tracking.SerialNumberId == 1 && tracking.MovementType == SerialMovementType.Returned &&
                tracking.ToLocationId == 1 && tracking.ReferenceId == 1 && tracking.ReferenceType == "SaleReturn" &&
                tracking.Notes == "Serial SN-0001-2026-000001 returned for 1: Customer return"), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(SerialNumber), 1, "Return", It.IsAny<object?>(),
                It.IsAny<object?>(), 1, "System", "Returned serial SN-0001-2026-000001 for return 1", It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReturnAsync_TrackingWriteFails_RollsBackAndPreservesOriginalException()
        {
            SetupSerialAsSold();
            var trackingFailure = new InvalidOperationException("Tracking write failed.");
            _trackingRepoMock.Setup(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(trackingFailure);
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Rollback failed."));
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.ReturnAsync("SN-0001-2026-000001", 1, 1, "Customer return"));

            Assert.Same(trackingFailure, exception);
            Assert.Equal("Rollback failed.", Assert.IsType<InvalidOperationException>(exception.Data["RollbackFailure"]).Message);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.Is<SerialNumber>(serial => serial.Status == SerialStatus.Returned), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task ReturnAsync_AuditWriteFails_RollsBackSerialAndTrackingWrites()
        {
            SetupSerialAsSold();
            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _auditServiceMock.Setup(a => a.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Audit write failed."));
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.ReturnAsync("SN-0001-2026-000001", 1, 1, "Customer return"));

            Assert.Equal("Audit write failed.", exception.Message);
            _auditServiceMock.Verify(a => a.LogRequiredAsync(nameof(SerialNumber), 1, "Return", It.IsAny<object?>(),
                It.IsAny<object?>(), 1, "System", "Returned serial SN-0001-2026-000001 for return 1", It.IsAny<CancellationToken>()), Times.Once);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.Is<SerialNumber>(serial => serial.Status == SerialStatus.Returned), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.Is<SerialTracking>(tracking => tracking.MovementType == SerialMovementType.Returned), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWorkMock.Verify(u => u.RollbackAsync(It.Is<CancellationToken>(token => token == CancellationToken.None)), Times.Once);
        }

        [Fact]
        public async Task TransferAsync_ValidSerial_TransfersSerial()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var serialNumber = "SN-0001-2026-000001";

            // Act
            var result = await service.TransferAsync(serialNumber, 1, 2, 1, 1);

            // Assert
            Assert.NotNull(result);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task MarkExpiredAsync_ValidSerial_MarksExpired()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var serialNumber = "SN-0001-2026-000001";

            // Act
            var result = await service.MarkExpiredAsync(serialNumber, 1);

            // Assert
            Assert.NotNull(result);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task MarkDamagedAsync_ValidSerial_MarksDamaged()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();
            var serialNumber = "SN-0001-2026-000001";

            // Act
            var result = await service.MarkDamagedAsync(serialNumber, "Physical damage", 1);

            // Assert
            Assert.NotNull(result);
            _serialNumberRepoMock.Verify(r => r.UpdateAsync(It.IsAny<SerialNumber>(), It.IsAny<CancellationToken>()), Times.Once);
            _trackingRepoMock.Verify(r => r.AddAsync(It.IsAny<SerialTracking>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ValidateSerialAsync_ValidSerial_ReturnsTrue()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.ValidateSerialAsync("SN-0001-2026-000001", 1);

            // Assert
            Assert.True(result);
        }

        [Fact]
        public async Task ValidateSerialAsync_InvalidSerial_ReturnsFalse()
        {
            // Arrange
            _serialNumberRepoMock.Setup(r => r.GetBySerialNumberAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SerialNumber?)null);
            var service = CreateService();

            // Act
            var result = await service.ValidateSerialAsync("INVALID", 1);

            // Assert
            Assert.False(result);
        }

        [Fact]
        public async Task GenerateSerialNumberAsync_GeneratesValidFormat()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GenerateSerialNumberAsync(1);

            // Assert
            Assert.NotNull(result);
            Assert.StartsWith("SN-0001-2026-", result);
            Assert.Contains("-", result.Substring(9)); // Has components
        }

        [Fact]
        public async Task GetAllSerialsAsync_NoLocationFilter_ReturnsAllActiveSerials()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GetAllSerialsAsync();

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
        }

        [Fact]
        public async Task GetAllSerialsAsync_WithLocationFilter_ReturnsFilteredSerials()
        {
            // Arrange
            SetupHappyPath();
            var service = CreateService();

            // Act
            var result = await service.GetAllSerialsAsync(1);

            // Assert
            Assert.NotNull(result);
            Assert.Single(result);
        }
    }
}
