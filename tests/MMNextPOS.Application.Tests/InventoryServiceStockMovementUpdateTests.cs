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
    public class InventoryServiceStockMovementUpdateTests
    {
        private static Mock<IUnitOfWork> CreateUnitOfWorkMock()
        {
            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            unitOfWork.Setup(work => work.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            unitOfWork.Setup(work => work.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            return unitOfWork;
        }

        [Theory]
        [InlineData("Receive", "Receive", 10, 6, -4)]
        [InlineData("Receive", "Issue", 10, 4, -14)]
        [InlineData("Issue", "Receive", 4, 10, 14)]
        [InlineData("Adjust", "Adjust", 10, 6, -4)]
        [InlineData("Adjust", "Adjust", 10, -2, -12)]
        public async Task UpdateStockMovementAsync_AppliesOnlyTheNetStockDelta(
            string oldMovementType,
            string newMovementType,
            int oldQuantity,
            int newQuantity,
            int expectedNetDelta)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedMovement = new StockMovement { Id = 17, MovementType = oldMovementType };
            var stockAdjustments = new List<int>();
            var oldDetail = new StockMovementDetail
            {
                Id = 31,
                StockMovementId = storedMovement.Id,
                ProductId = 9,
                Quantity = oldQuantity
            };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => storedMovement);
            movementRepository
                .Setup(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .Callback<StockMovement, CancellationToken>((updated, _) => storedMovement.MovementType = updated.MovementType)
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { oldDetail });
            detailRepository
                .Setup(repository => repository.DeleteAsync(oldDetail.Id, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) => detail);
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((_, adjustment, _, _, _) => stockAdjustments.Add(adjustment))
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
                .Returns(Task.CompletedTask);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);
            var replacementMovement = new StockMovement
            {
                Id = storedMovement.Id,
                MovementType = newMovementType
            };
            var replacementDetail = new StockMovementDetail
            {
                ProductId = oldDetail.ProductId,
                Quantity = newQuantity
            };

            await service.UpdateStockMovementAsync(
                replacementMovement,
                new[] { replacementDetail },
                CancellationToken.None);

            Assert.Equal(new[] { expectedNetDelta }, stockAdjustments);
            Assert.Equal(storedMovement.Id, replacementDetail.StockMovementId);
            movementRepository.Verify(
                repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            movementRepository.Verify(
                repository => repository.UpdateAsync(replacementMovement, It.IsAny<CancellationToken>()),
                Times.Once);
            detailRepository.Verify(
                repository => repository.DeleteAsync(oldDetail.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            detailRepository.Verify(
                repository => repository.AddAsync(replacementDetail, It.IsAny<CancellationToken>()),
                Times.Once);
            auditService.Verify(service => service.LogRequiredAsync(
                nameof(StockMovement),
                storedMovement.Id,
                "Update",
                It.IsAny<object?>(),
                It.IsAny<object?>(),
                1,
                "System",
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateStockMovementAsync_ReducingReceiptUsesNetDeltaAndAvoidsTransientUnderflow()
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedMovement = new StockMovement { Id = 17, MovementType = "Receive" };
            var oldDetail = new StockMovementDetail
            {
                Id = 31,
                StockMovementId = storedMovement.Id,
                ProductId = 9,
                Quantity = 10
            };
            var currentStock = 3;
            var stockAdjustments = new List<int>();

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedMovement);
            movementRepository
                .Setup(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { oldDetail });
            detailRepository
                .Setup(repository => repository.DeleteAsync(oldDetail.Id, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) => detail);
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((_, adjustment, _, _, _) =>
                {
                    stockAdjustments.Add(adjustment);
                    var nextStock = (long)currentStock + adjustment;
                    if (nextStock < 0)
                        throw new InvalidOperationException("Stock cannot go below zero");
                    currentStock = (int)nextStock;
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
                .Returns(Task.CompletedTask);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            await service.UpdateStockMovementAsync(
                new StockMovement { Id = storedMovement.Id, MovementType = "Receive", MovementNo = "MOV-17" },
                new[] { new StockMovementDetail { ProductId = oldDetail.ProductId, Quantity = 8 } },
                CancellationToken.None);

            Assert.Equal(new[] { -2 }, stockAdjustments);
            Assert.Equal(1, currentStock);
            unitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateStockMovementAsync_AggregatesDuplicateProductsSkipsZeroNetAndOrdersAdjustments()
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedMovement = new StockMovement { Id = 17, MovementType = "Receive" };
            var oldDetails = new[]
            {
                new StockMovementDetail { Id = 31, StockMovementId = 17, ProductId = 9, Quantity = 4 },
                new StockMovementDetail { Id = 32, StockMovementId = 17, ProductId = 9, Quantity = 6 },
                new StockMovementDetail { Id = 33, StockMovementId = 17, ProductId = 10, Quantity = 5 }
            };
            var replacementDetails = new[]
            {
                new StockMovementDetail { ProductId = 9, Quantity = 3 },
                new StockMovementDetail { ProductId = 9, Quantity = 2 },
                new StockMovementDetail { ProductId = 10, Quantity = 5 },
                new StockMovementDetail { ProductId = 8, Quantity = 4 }
            };
            var stockAdjustments = new List<(int ProductId, int Adjustment)>();

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedMovement);
            movementRepository
                .Setup(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(oldDetails);
            detailRepository
                .Setup(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) => detail);
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, adjustment, _, _, _) =>
                    stockAdjustments.Add((productId, adjustment)))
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
                .Returns(Task.CompletedTask);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            await service.UpdateStockMovementAsync(
                new StockMovement { Id = storedMovement.Id, MovementType = "Receive", MovementNo = "MOV-17" },
                replacementDetails,
                CancellationToken.None);

            Assert.Equal(new[] { (8, 4), (9, -5) }, stockAdjustments);
            productRepository.Verify(
                repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()),
                Times.Exactly(2));
            unitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task UpdateStockMovementAsync_ReplacementDetailFailure_RollsBackAndDoesNotCommit()
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedMovement = new StockMovement { Id = 17, MovementType = "Receive" };
            var oldDetail = new StockMovementDetail
            {
                Id = 31,
                StockMovementId = storedMovement.Id,
                ProductId = 9,
                Quantity = 10
            };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedMovement);
            movementRepository
                .Setup(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { oldDetail });
            detailRepository
                .Setup(repository => repository.DeleteAsync(oldDetail.Id, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Injected replacement detail failure."));
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateStockMovementAsync(
                new StockMovement { Id = storedMovement.Id, MovementType = "Receive" },
                new[] { new StockMovementDetail { ProductId = oldDetail.ProductId, Quantity = 6 } },
                CancellationToken.None));

            unitOfWork.Verify(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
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
        }

        [Theory]
        [InlineData("Receive", 0)]
        [InlineData("Receive", -1)]
        [InlineData("Issue", 0)]
        [InlineData("Issue", -1)]
        [InlineData("Damaged", 0)]
        [InlineData("Damaged", -1)]
        [InlineData("Lost", 0)]
        [InlineData("Lost", -1)]
        [InlineData("Adjust", 0)]
        public async Task AddStockMovementAsync_InvalidDetailQuantityIsRejectedBeforeWrites(string movementType, int quantity)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                CreateUnitOfWorkMock().Object);

            await Assert.ThrowsAsync<System.ArgumentOutOfRangeException>(() => service.AddStockMovementAsync(
                new StockMovement { MovementType = movementType },
                new[] { new StockMovementDetail { ProductId = 9, Quantity = quantity } },
                CancellationToken.None));

            movementRepository.Verify(
                repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()),
                Times.Never);
            productRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Receive", 0)]
        [InlineData("Receive", -1)]
        [InlineData("Issue", 0)]
        [InlineData("Issue", -1)]
        [InlineData("Damaged", 0)]
        [InlineData("Damaged", -1)]
        [InlineData("Lost", 0)]
        [InlineData("Lost", -1)]
        [InlineData("Adjust", 0)]
        public async Task UpdateStockMovementAsync_InvalidReplacementQuantityIsRejectedBeforeWrites(string movementType, int quantity)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedMovement = new StockMovement { Id = 17, MovementType = "Receive" };
            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(storedMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(storedMovement);
            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            await Assert.ThrowsAsync<System.ArgumentOutOfRangeException>(() => service.UpdateStockMovementAsync(
                new StockMovement { Id = storedMovement.Id, MovementType = movementType },
                new[] { new StockMovementDetail { ProductId = 9, Quantity = quantity } },
                CancellationToken.None));

            detailRepository.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            movementRepository.Verify(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Never);
            productRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task AddStockMovementAsync_NegativeAdjustmentDetailRemainsSupported()
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var movement = new StockMovement { Id = 17, MovementType = "Adjust", MovementNo = "ADJ-17" };
            var stockAdjustments = new List<int>();
            movementRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(movement);
            movementRepository
                .Setup(repository => repository.GetByIdAsync(movement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(movement);
            detailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) => detail);
            productRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((_, adjustment, _, _, _) => stockAdjustments.Add(adjustment))
                .Returns(Task.CompletedTask);
            auditService
                .Setup(service => service.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                CreateUnitOfWorkMock().Object);

            await service.AddStockMovementAsync(
                movement,
                new[] { new StockMovementDetail { ProductId = 9, Quantity = -3 } },
                CancellationToken.None);

            Assert.Equal(new[] { -3 }, stockAdjustments);
        }

        [Theory]
        [InlineData("TransferOut", "Receive")]
        [InlineData("Receive", "Assembly")]
        [InlineData("Void", "Issue")]
        [InlineData("Receive", "Expired")]
        public async Task UpdateStockMovementAsync_UnsupportedExistingOrReplacementTypeIsRejectedBeforeWrites(
            string existingType,
            string replacementType)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var existingMovement = new StockMovement { Id = 17, MovementType = existingType };
            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(existingMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingMovement);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.UpdateStockMovementAsync(
                    new StockMovement { Id = existingMovement.Id, MovementType = replacementType },
                    new[] { new StockMovementDetail { ProductId = 9, Quantity = 2 } },
                    CancellationToken.None));

            Assert.Contains("no explicit product stock effect rule", failure.Message);
            detailRepository.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            detailRepository.Verify(
                repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()),
                Times.Never);
            movementRepository.Verify(
                repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()),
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
            unitOfWork.Verify(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Sale", true)]
        [InlineData("Purchase", true)]
        [InlineData("Return", true)]
        [InlineData("Sale", false)]
        [InlineData("Purchase", false)]
        [InlineData("Return", false)]
        public async Task UpdateStockMovementAsync_SourceManagedTypeIsRejectedBeforeDetailsAndWrites(
            string movementType,
            bool isStoredMovement)
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            var productRepository = new Mock<IProductRepository>();
            var auditService = new Mock<IAuditService>();
            var unitOfWork = CreateUnitOfWorkMock();
            var storedType = isStoredMovement ? movementType : "Receive";
            var replacementType = isStoredMovement ? "Receive" : movementType;
            var existingMovement = new StockMovement { Id = 17, MovementType = storedType };

            movementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(existingMovement.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existingMovement);

            var service = new InventoryService(
                movementRepository.Object,
                detailRepository.Object,
                Mock.Of<IAssemblyRepository>(),
                Mock.Of<IAssemblyDetailRepository>(),
                productRepository.Object,
                Mock.Of<IStockTransferRepository>(),
                Mock.Of<IStockTransferDetailRepository>(),
                auditService.Object,
                unitOfWork.Object);

            var failure = await Assert.ThrowsAsync<System.InvalidOperationException>(() =>
                service.UpdateStockMovementAsync(
                    new StockMovement { Id = existingMovement.Id, MovementType = replacementType },
                    new[] { new StockMovementDetail { ProductId = 9, Quantity = 2 } },
                    CancellationToken.None));

            Assert.Contains("source document", failure.Message.ToLowerInvariant());
            detailRepository.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            detailRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            movementRepository.Verify(repository => repository.UpdateAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Never);
            productRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            unitOfWork.Verify(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            unitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            unitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
