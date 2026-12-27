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
    /// <summary>
    /// Regression tests from the inventory/warehouse audit: assembly
    /// builds must consume components, transfer cancel must restore
    /// only the unreceived remainder, movement edits must reverse the
    /// old detail, and per-location balances must be honoured.
    /// </summary>
    public class InventoryAuditTests
    {
        [Theory]
        [InlineData("Receive", 5, 5)]
        [InlineData("Issue", 5, -5)]
        [InlineData("TransferIn", 5, 5)]
        [InlineData("TransferOut", 5, -5)]
        [InlineData("Adjust", -3, -3)]
        [InlineData("Sale", 5, -5)]
        [InlineData("Void", 5, 5)]
        public void SignedAdjustment_MapsMovementTypes(string type, int qty, int expected)
        {
            Assert.Equal(expected, InventoryService.SignedAdjustment(type, qty));
        }

        [Fact]
        public void SignedAdjustment_UnknownType_Throws()
        {
            Assert.Throws<InvalidOperationException>(
                () => InventoryService.SignedAdjustment("Teleport", 5));
        }

        [Fact]
        public async Task BuildAssembly_DecrementsComponentsAndIncrementsOutput()
        {
            var assemblyRepo = new Mock<IAssemblyRepository>();
            var detailRepo = new Mock<IAssemblyDetailRepository>();
            var productRepo = new Mock<IProductRepository>();
            var movement = new Mock<IStockMovementService>();
            var uow = new Mock<IUnitOfWork>();
            var audit = new Mock<IAuditService>();

            var assembly = new Assembly
            {
                Id = 1, AssemblyNo = "ASM-1", OutputProductId = 100,
                OutputQuantity = 1, Status = "Active"
            };
            assemblyRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(assembly);
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<AssemblyDetail>
                {
                    new() { Id = 1, AssemblyId = 1, ComponentProductId = 1, Quantity = 2, UnitCost = 10m },
                    new() { Id = 2, AssemblyId = 1, ComponentProductId = 1, Quantity = 3, UnitCost = 10m }
                });
            productRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 1, Name = "Part", StockQuantity = 100 });
            productRepo.Setup(r => r.TryDecrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            productRepo.Setup(r => r.TryIncrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var service = new AssemblyService(
                assemblyRepo.Object, detailRepo.Object, productRepo.Object,
                movement.Object, uow.Object, audit.Object);

            await service.BuildAssemblyAsync(1, quantity: 2, userId: 1);

            // Duplicate BOM lines aggregate: (2+3) x 2 builds = 10.
            productRepo.Verify(r => r.TryDecrementStockAsync(
                1, 10, 1, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            productRepo.Verify(r => r.TryIncrementStockAsync(
                100, 2, 1, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CancelTransfer_RestoresOnlyUnreceivedQuantity()
        {
            var transferRepo = new Mock<IStockTransferRepository>();
            var detailRepo = new Mock<IStockTransferDetailRepository>();
            var productRepo = new Mock<IProductRepository>();
            var movement = new Mock<IStockMovementService>();
            var uow = new Mock<IUnitOfWork>();
            var audit = new Mock<IAuditService>();

            var transfer = new StockTransfer
            {
                Id = 1, TransferNo = "ST-1", FromLocationId = 1, ToLocationId = 2,
                Status = "PartiallyReceived"
            };
            transferRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(transfer);
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StockTransferDetail>
                {
                    new() { Id = 1, StockTransferId = 1, ProductId = 7, Quantity = 10, ReceivedQuantity = 4 }
                });
            productRepo.Setup(r => r.TryIncrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var service = new StockTransferService(
                transferRepo.Object, detailRepo.Object, productRepo.Object,
                movement.Object, uow.Object, audit.Object);

            await service.CancelTransferAsync(1, userId: 1, reason: "test");

            // 10 shipped, 4 received -> restore 6, never decrement.
            productRepo.Verify(r => r.TryIncrementStockAsync(
                7, 6, 1, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            productRepo.Verify(r => r.TryDecrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceiveTransfer_RejectsNonPositiveQuantity()
        {
            var transferRepo = new Mock<IStockTransferRepository>();
            var detailRepo = new Mock<IStockTransferDetailRepository>();
            var productRepo = new Mock<IProductRepository>();
            var movement = new Mock<IStockMovementService>();
            var uow = new Mock<IUnitOfWork>();
            var audit = new Mock<IAuditService>();

            transferRepo.Setup(r => r.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StockTransfer
                {
                    Id = 1, TransferNo = "ST-1", FromLocationId = 1,
                    ToLocationId = 2, Status = "InTransit"
                });
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StockTransferDetail>
                {
                    new() { Id = 1, StockTransferId = 1, ProductId = 7, Quantity = 10, ReceivedQuantity = 0 }
                });

            var service = new StockTransferService(
                transferRepo.Object, detailRepo.Object, productRepo.Object,
                movement.Object, uow.Object, audit.Object);

            await Assert.ThrowsAsync<ValidationException>(() =>
                service.ReceiveTransferAsync(
                    1, new[] { (1, 0, (string?)null) }, receivedByUserId: 1));
        }

        [Fact]
        public async Task UpdateStockMovement_ReversesOldDetailBeforeApplyingNew()
        {
            var movementRepo = new Mock<IStockMovementRepository>();
            var detailRepo = new Mock<IStockMovementDetailRepository>();
            var productRepo = new Mock<IProductRepository>();
            var audit = new Mock<IAuditService>();

            var movement = new StockMovement
            {
                Id = 5, MovementNo = "MOV-5", MovementType = "Receive", LocationId = 1
            };
            movementRepo.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
                .ReturnsAsync(movement);
            detailRepo.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StockMovementDetail>
                {
                    new() { Id = 9, StockMovementId = 5, ProductId = 3, Quantity = 10 }
                });
            detailRepo.Setup(r => r.AddAsync(
                    It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail d, CancellationToken _) => d);

            var service = new InventoryService(
                movementRepo.Object, detailRepo.Object,
                new Mock<IAssemblyRepository>().Object,
                new Mock<IAssemblyDetailRepository>().Object,
                productRepo.Object,
                new Mock<IStockTransferRepository>().Object,
                new Mock<IStockTransferDetailRepository>().Object,
                audit.Object);

            await service.UpdateStockMovementAsync(
                movement,
                new[] { new StockMovementDetail { ProductId = 3, Quantity = 4 } });

            // Old +10 reversed, new +4 applied: net -6, not +14.
            productRepo.Verify(r => r.AdjustStockAsync(
                3, -10, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Once);
            productRepo.Verify(r => r.AdjustStockAsync(
                3, 4, It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GetAvailableStock_UsesLocationBalanceWhenTracked()
        {
            var productRepo = new Mock<IProductRepository>();
            var locationRepo = new Mock<IProductLocationStockRepository>();
            productRepo.Setup(r => r.GetByIdAsync(3, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 3, StockQuantity = 100 });
            locationRepo.Setup(r => r.GetQuantityAsync(3, 2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(7);
            locationRepo.Setup(r => r.GetQuantityAsync(3, 9, It.IsAny<CancellationToken>()))
                .ReturnsAsync((int?)null);

            var service = new InventoryService(
                new Mock<IStockMovementRepository>().Object,
                new Mock<IStockMovementDetailRepository>().Object,
                new Mock<IAssemblyRepository>().Object,
                new Mock<IAssemblyDetailRepository>().Object,
                productRepo.Object,
                new Mock<IStockTransferRepository>().Object,
                new Mock<IStockTransferDetailRepository>().Object,
                new Mock<IAuditService>().Object,
                locationRepo.Object);

            Assert.Equal(7, await service.GetAvailableStockAsync(3, locationId: 2));
            Assert.Equal(100, await service.GetAvailableStockAsync(3, locationId: 9));
            Assert.Equal(100, await service.GetAvailableStockAsync(3));
            Assert.False(await service.HasSufficientStockAsync(3, 8, locationId: 2));
        }

        [Fact]
        public async Task DeleteLocation_WithTrackedStock_IsBlocked()
        {
            var locationRepo = new Mock<ILocationRepository>();
            var locationStockRepo = new Mock<IProductLocationStockRepository>();
            locationStockRepo.Setup(r => r.GetByLocationAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ProductLocationStock>
                {
                    new() { ProductId = 3, LocationId = 2, Quantity = 5 }
                });

            var service = new LocationService(locationRepo.Object, locationStockRepo.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.DeleteAsync(2));
            locationRepo.Verify(
                r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }
    }
}
