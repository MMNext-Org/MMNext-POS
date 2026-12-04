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
    public class InventoryServiceStockMovementCreateTests
    {
        [Fact]
        public async Task AddStockMovementAsync_AggregatesDuplicateProductsAndAdjustsInAscendingProductOrder()
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { MovementType = "Receive", MovementNo = "REC-41" };
            var details = new[]
            {
                new StockMovementDetail { ProductId = 9, Quantity = 2 },
                new StockMovementDetail { ProductId = 4, Quantity = 5 },
                new StockMovementDetail { ProductId = 9, Quantity = 3 }
            };

            movementRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovement saved, CancellationToken _) =>
                {
                    events.Add("header");
                    saved.Id = 41;
                    return saved;
                });
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) =>
                {
                    events.Add($"detail:{detail.ProductId}");
                    return detail;
                });
            var stockAdjustments = new List<(int ProductId, int Adjustment)>();
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, adjustment, _, _, _) =>
                {
                    events.Add($"stock:{productId}:{adjustment}");
                    stockAdjustments.Add((productId, adjustment));
                })
                .Returns(Task.CompletedTask);
            auditService
                .Setup(service => service.LogRequiredAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("audit"))
                .Returns(Task.CompletedTask);

            var service = CreateService(movementRepository, detailRepository, productRepository, auditService, unitOfWork);
            var result = await service.AddStockMovementAsync(movement, details, CancellationToken.None);

            Assert.Equal(41, result.Id);
            Assert.All(details, detail => Assert.Equal(41, detail.StockMovementId));
            Assert.Equal(new[] { (4, 5), (9, 5) }, stockAdjustments);
            Assert.Equal(
                new[] { "begin", "header", "detail:9", "detail:4", "detail:9", "stock:4:5", "stock:9:5", "audit", "commit" },
                events);
            unitOfWork.Verify(work => work.BeginTransactionAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                nameof(StockMovement),
                41,
                "Create",
                null,
                result,
                1,
                "System",
                "Created stock movement REC-41",
                CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task AddStockMovementAsync_RequiredAuditFailureRollsBackHeaderDetailsAndStockWrites()
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { Id = 41, MovementType = "Receive", MovementNo = "REC-41" };

            movementRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovement saved, CancellationToken _) =>
                {
                    events.Add("header");
                    saved.Id = 41;
                    return saved;
                });
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) =>
                {
                    events.Add("detail");
                    return detail;
                });
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("stock"))
                .Returns(Task.CompletedTask);
            auditService
                .Setup(service => service.LogRequiredAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("audit"))
                .ThrowsAsync(new InvalidOperationException("Injected audit failure."));

            var service = CreateService(movementRepository, detailRepository, productRepository, auditService, unitOfWork);
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddStockMovementAsync(
                movement,
                new[] { new StockMovementDetail { ProductId = 9, Quantity = 2 } },
                CancellationToken.None));

            Assert.Equal("Injected audit failure.", failure.Message);
            Assert.Equal(new[] { "begin", "header", "detail", "stock", "audit", "rollback" }, events);
            unitOfWork.Verify(work => work.BeginTransactionAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private static Mock<IUnitOfWork> CreateUnitOfWorkMock(List<string> events)
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork
                .Setup(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("begin"))
                .Returns(Task.CompletedTask);
            unitOfWork
                .Setup(work => work.CommitAsync(It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("commit"))
                .Returns(Task.CompletedTask);
            unitOfWork
                .Setup(work => work.RollbackAsync(It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("rollback"))
                .Returns(Task.CompletedTask);
            return unitOfWork;
        }

        private static InventoryService CreateService(
            Mock<IStockMovementRepository> movementRepository,
            Mock<IStockMovementDetailRepository> detailRepository,
            Mock<IProductRepository> productRepository,
            Mock<IAuditService> auditService,
            Mock<IUnitOfWork> unitOfWork)
        {
            return new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);
        }
    }
}
