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
    public class InventoryServiceStockMovementDeleteTests
    {
        [Fact]
        public async Task DeleteStockMovementAsync_LocksHeaderReversesAggregatedStockAuditsAndCommits()
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { Id = 17, MovementNo = "MOV-17", MovementType = "Receive" };
            var details = new[]
            {
                new StockMovementDetail { Id = 31, StockMovementId = movement.Id, ProductId = 9, Quantity = 4 },
                new StockMovementDetail { Id = 32, StockMovementId = movement.Id, ProductId = 9, Quantity = 6 },
                new StockMovementDetail { Id = 33, StockMovementId = movement.Id, ProductId = 8, Quantity = 5 },
                new StockMovementDetail { Id = 34, StockMovementId = 18, ProductId = 7, Quantity = 99 }
            };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("lock-header"))
                .ReturnsAsync(movement);
            movementRepository
                .Setup(repository => repository.DeleteAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("delete-header"))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("read-details"))
                .ReturnsAsync(details);
            detailRepository
                .Setup(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Callback<int, CancellationToken>((detailId, _) => events.Add($"delete-detail:{detailId}"))
                .Returns(Task.CompletedTask);
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, adjustment, _, _, _) =>
                    events.Add($"stock:{productId}:{adjustment}"))
                .Returns(Task.CompletedTask);
            auditService
                .Setup(service => service.LogRequiredAsync(
                    nameof(StockMovement),
                    movement.Id,
                    "Delete",
                    movement,
                    null,
                    1,
                    "System",
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("audit"))
                .Returns(Task.CompletedTask);

            var service = CreateService(
                movementRepository,
                detailRepository,
                productRepository,
                auditService,
                unitOfWork);

            await service.DeleteStockMovementAsync(movement.Id, CancellationToken.None);

            Assert.Equal(new[]
            {
                "begin",
                "lock-header",
                "read-details",
                "stock:8:-5",
                "stock:9:-10",
                "delete-detail:31",
                "delete-detail:32",
                "delete-detail:33",
                "delete-header",
                "audit",
                "commit"
            }, events);
            movementRepository.Verify(
                repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            movementRepository.Verify(
                repository => repository.GetByIdAsync(movement.Id, It.IsAny<CancellationToken>()),
                Times.Never);
            productRepository.Verify(
                repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()),
                Times.Exactly(2));
            unitOfWork.Verify(work => work.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteStockMovementAsync_DetailDeleteFailureRollsBackAndStopsFurtherWrites()
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { Id = 17, MovementNo = "MOV-17", MovementType = "Receive" };
            var detail = new StockMovementDetail
            {
                Id = 31,
                StockMovementId = movement.Id,
                ProductId = 9,
                Quantity = 4
            };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("lock-header"))
                .ReturnsAsync(movement);
            movementRepository
                .Setup(repository => repository.DeleteAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("delete-header"))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("read-details"))
                .ReturnsAsync(new[] { detail });
            detailRepository
                .Setup(repository => repository.DeleteAsync(detail.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("delete-detail"))
                .ThrowsAsync(new System.InvalidOperationException("Injected detail deletion failure."));
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, adjustment, _, _, _) =>
                    events.Add($"stock:{productId}:{adjustment}"))
                .Returns(Task.CompletedTask);

            var service = CreateService(
                movementRepository,
                detailRepository,
                productRepository,
                auditService,
                unitOfWork);

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.DeleteStockMovementAsync(movement.Id, CancellationToken.None));

            Assert.Equal("Injected detail deletion failure.", failure.Message);
            Assert.Equal(new[]
            {
                "begin",
                "lock-header",
                "read-details",
                "stock:9:-4",
                "delete-detail",
                "rollback"
            }, events);
            movementRepository.Verify(
                repository => repository.DeleteAsync(movement.Id, It.IsAny<CancellationToken>()),
                Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData("Opening")]
        [InlineData("TransferIn")]
        [InlineData("TransferOut")]
        [InlineData("Assembly")]
        [InlineData("Deassembly")]
        [InlineData("Expired")]
        [InlineData("Void")]
        [InlineData("CycleCount")]
        [InlineData("UnmappedLegacyType")]
        public async Task DeleteStockMovementAsync_UnsupportedMovementTypeIsRejectedBeforeWrites(string movementType)
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { Id = 17, MovementNo = "MOV-17", MovementType = movementType };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("lock-header"))
                .ReturnsAsync(movement);

            var service = CreateService(
                movementRepository,
                detailRepository,
                productRepository,
                auditService,
                unitOfWork);

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.DeleteStockMovementAsync(movement.Id, CancellationToken.None));

            Assert.Contains("no explicit product stock effect rule", failure.Message);
            Assert.Equal(new[] { "begin", "lock-header", "rollback" }, events);
            detailRepository.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            movementRepository.Verify(
                repository => repository.DeleteAsync(movement.Id, It.IsAny<CancellationToken>()),
                Times.Never);
            productRepository.Verify(
                repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(),
                It.IsAny<int>(),
                It.IsAny<string>(),
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                It.IsAny<int?>(),
                It.IsAny<string?>(),
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData("Opening")]
        [InlineData("TransferIn")]
        [InlineData("TransferOut")]
        [InlineData("Assembly")]
        [InlineData("Deassembly")]
        [InlineData("Expired")]
        [InlineData("Void")]
        [InlineData("CycleCount")]
        [InlineData("UnmappedLegacyType")]
        public async Task AddStockMovementAsync_UnsupportedMovementTypeIsRejectedBeforePersistence(string movementType)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var service = CreateService(
                movementRepository,
                detailRepository,
                productRepository,
                new Mock<IAuditService>(),
                CreateUnitOfWorkMock(new List<string>()));

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.AddStockMovementAsync(
                    new StockMovement { MovementType = movementType },
                    new[] { new StockMovementDetail { ProductId = 9, Quantity = 2 } },
                    CancellationToken.None));

            Assert.Contains("no explicit product stock effect rule", failure.Message);
            movementRepository.Verify(
                repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()),
                Times.Never);
            productRepository.Verify(
                repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task DeleteStockMovementAsync_MissingHeaderDoesNotDeleteOrphanDetails()
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(17, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("lock-header"))
                .ReturnsAsync((StockMovement?)null);

            var service = CreateService(
                movementRepository,
                detailRepository,
                new Mock<IProductRepository>(),
                new Mock<IAuditService>(),
                unitOfWork);

            await Assert.ThrowsAsync<System.Collections.Generic.KeyNotFoundException>(() =>
                service.DeleteStockMovementAsync(17, CancellationToken.None));

            Assert.Equal(new[] { "begin", "lock-header", "rollback" }, events);
            detailRepository.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            movementRepository.Verify(
                repository => repository.DeleteAsync(17, It.IsAny<CancellationToken>()),
                Times.Never);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Sale")]
        [InlineData("Purchase")]
        [InlineData("Return")]
        public async Task DeleteStockMovementAsync_SourceManagedTypeIsRejectedBeforeDetailsAndWrites(string movementType)
        {
            var events = new List<string>();
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock(events);
            var movement = new StockMovement { Id = 17, MovementNo = "MOV-17", MovementType = movementType };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => events.Add("lock-header"))
                .ReturnsAsync(movement);

            var service = CreateService(movementRepository, detailRepository, productRepository, auditService, unitOfWork);

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.DeleteStockMovementAsync(movement.Id, CancellationToken.None));

            Assert.Contains("source document", failure.Message.ToLowerInvariant());
            Assert.Equal(new[] { "begin", "lock-header", "rollback" }, events);
            detailRepository.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            movementRepository.Verify(repository => repository.DeleteAsync(movement.Id, It.IsAny<CancellationToken>()), Times.Never);
            productRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Sale")]
        [InlineData("Purchase")]
        [InlineData("Return")]
        public async Task AddStockMovementAsync_SourceManagedTypeIsRejectedBeforePersistence(string movementType)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var service = CreateService(
                movementRepository,
                detailRepository,
                productRepository,
                auditService,
                CreateUnitOfWorkMock(new List<string>()));

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.AddStockMovementAsync(
                    new StockMovement { MovementType = movementType },
                    new[] { new StockMovementDetail { ProductId = 9, Quantity = 2 } },
                    CancellationToken.None));

            Assert.Contains("source document", failure.Message.ToLowerInvariant());
            movementRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            productRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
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
