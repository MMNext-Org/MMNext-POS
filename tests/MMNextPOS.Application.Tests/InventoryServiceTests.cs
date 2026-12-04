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
    public class InventoryServiceTests
    {
        private readonly Mock<IStockMovementRepository> _stockMovementRepoMock = new();
        private readonly Mock<IStockMovementDetailRepository> _stockMovementDetailRepoMock = new();
        private readonly Mock<IAssemblyRepository> _assemblyRepoMock = new();
        private readonly Mock<IAssemblyDetailRepository> _assemblyDetailRepoMock = new();
        private readonly Mock<IProductRepository> _productRepoMock = new();
        private readonly Mock<IStockTransferRepository> _stockTransferRepoMock = new();
        private readonly Mock<IStockTransferDetailRepository> _stockTransferDetailRepoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();

        private IInventoryService CreateService()
        {
            return new InventoryService(
                _stockMovementRepoMock.Object,
                _stockMovementDetailRepoMock.Object,
                _assemblyRepoMock.Object,
                _assemblyDetailRepoMock.Object,
                _productRepoMock.Object,
                _stockTransferRepoMock.Object,
                _stockTransferDetailRepoMock.Object,
                _auditServiceMock.Object,
                _unitOfWorkMock.Object);
        }

        private static List<StockMovement> CreateStockMovements()
        {
            return new List<StockMovement>
            {
                new() { Id = 1, MovementNo = "MOV-001", MovementType = "Receive", LocationId = 1, MovementDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) },
                new() { Id = 2, MovementNo = "MOV-002", MovementType = "Issue", LocationId = 1, MovementDate = new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc) },
                new() { Id = 3, MovementNo = "MOV-003", MovementType = "Receive", LocationId = 2, MovementDate = new DateTime(2026, 1, 3, 0, 0, 0, DateTimeKind.Utc) },
                new() { Id = 4, MovementNo = "MOV-004", MovementType = "Receive", LocationId = 1, MovementDate = new DateTime(2026, 1, 4, 0, 0, 0, DateTimeKind.Utc) },
                new() { Id = 5, MovementNo = "MOV-005", MovementType = "Receive", LocationId = 1, MovementDate = new DateTime(2026, 1, 5, 0, 0, 0, DateTimeKind.Utc) }
            };
        }

        [Fact]
        public async Task GetStockMovementsAsync_ReturnsFilteredResults()
        {
            var movements = CreateStockMovements();
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(movements);

            var service = CreateService();
            var result = await service.GetStockMovementsAsync(locationId: 1, movementType: "Receive", CancellationToken.None);

            Assert.Equal(new[] { 5, 4, 1 }, result.Select(movement => movement.Id));
        }

        [Fact]
        public async Task GetStockMovementsPageAsync_AppliesFiltersBeforePagingAndReturnsFilteredMetadata()
        {
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(CreateStockMovements());

            var service = CreateService();
            var result = await service.GetStockMovementsPageAsync(
                page: 1,
                pageSize: 2,
                locationId: 1,
                movementType: "Receive",
                cancellationToken: CancellationToken.None);

            Assert.Equal(new[] { 5, 4 }, result.Items.Select(movement => movement.Id));
            Assert.Equal(3, result.TotalCount);
            Assert.Equal(1, result.Page);
            Assert.Equal(2, result.PageSize);
            Assert.Equal(2, result.TotalPages);
        }

        [Fact]
        public async Task GetStockMovementsPageAsync_SecondPageReturnsNewestFirstItems()
        {
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(CreateStockMovements());

            var service = CreateService();
            var result = await service.GetStockMovementsPageAsync(page: 2, pageSize: 2);

            Assert.Equal(new[] { 3, 2 }, result.Items.Select(movement => movement.Id));
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(2, result.Page);
            Assert.Equal(2, result.PageSize);
            Assert.Equal(3, result.TotalPages);
        }

        [Fact]
        public async Task GetStockMovementsPageAsync_LastPageReturnsRemainingItem()
        {
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(CreateStockMovements());

            var service = CreateService();
            var result = await service.GetStockMovementsPageAsync(page: 3, pageSize: 2);

            Assert.Single(result.Items);
            Assert.Equal(1, result.Items[0].Id);
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(3, result.Page);
            Assert.Equal(2, result.PageSize);
        }

        [Fact]
        public async Task GetStockMovementsPageAsync_PageOutOfRangeReturnsEmptyItemsAndFilteredCount()
        {
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(CreateStockMovements());

            var service = CreateService();
            var result = await service.GetStockMovementsPageAsync(page: 4, pageSize: 2);

            Assert.Empty(result.Items);
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(4, result.Page);
            Assert.Equal(2, result.PageSize);
            Assert.Equal(3, result.TotalPages);
        }

        [Fact]
        public async Task GetStockMovementsPageAsync_NormalizesNonpositivePageArguments()
        {
            _stockMovementRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                  .ReturnsAsync(CreateStockMovements());

            var service = CreateService();
            var result = await service.GetStockMovementsPageAsync(page: 0, pageSize: 0);

            Assert.Equal(5, result.Items.Count);
            Assert.Equal(5, result.TotalCount);
            Assert.Equal(1, result.Page);
            Assert.Equal(20, result.PageSize);
            Assert.Equal(1, result.TotalPages);
        }
    }
}
