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
    public class InventoryServiceStockMovementDetailMutationTests
    {
        [Fact]
        public async Task AddStockMovementDetailAsync_LocksParentAndCommitsDetailStockAndRequiredAuditTogether()
        {
            var context = new TestContext();
            var movement = new StockMovement { Id = 17, MovementType = "Receive", MovementNo = "MOV-17" };
            var detail = new StockMovementDetail { StockMovementId = movement.Id, ProductId = 9, Quantity = 4 };
            context.MovementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-parent"))
                .ReturnsAsync(movement);
            context.DetailRepository
                .Setup(repository => repository.AddAsync(detail, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("add-detail"))
                .ReturnsAsync(detail);
            context.ProductRepository
                .Setup(repository => repository.AdjustStockAsync(9, 4, It.IsAny<string>(), 1, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("stock:9:4"))
                .Returns(Task.CompletedTask);
            context.AuditService
                .Setup(service => service.LogRequiredAsync(
                    nameof(StockMovementDetail), detail.Id, "Create", null, detail, 1, "System",
                    "Created stock movement detail", It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("audit"))
                .Returns(Task.CompletedTask);

            var result = await context.Service.AddStockMovementDetailAsync(detail, CancellationToken.None);

            Assert.Same(detail, result);
            Assert.Equal(new[] { "begin", "lock-parent", "add-detail", "stock:9:4", "audit", "commit" }, context.Events);
            context.MovementRepository.Verify(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()), Times.Once);
            context.UnitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
            context.UnitOfWork.Verify(work => work.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateStockMovementDetailAsync_ReplacesStockEffectNetOfExistingDetailInSortedProductOrder()
        {
            var context = new TestContext();
            var movement = new StockMovement { Id = 17, MovementType = "Receive", MovementNo = "MOV-17" };
            var existing = new StockMovementDetail { Id = 31, StockMovementId = movement.Id, ProductId = 9, Quantity = 10 };
            var replacement = new StockMovementDetail { Id = existing.Id, StockMovementId = movement.Id, ProductId = 4, Quantity = 7 };
            context.DetailRepository
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("preflight-detail"))
                .ReturnsAsync(existing);
            context.MovementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-parent"))
                .ReturnsAsync(movement);
            context.DetailRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-detail"))
                .ReturnsAsync(existing);
            context.ProductRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), 1, It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, delta, _, _, _) => context.Events.Add($"stock:{productId}:{delta}"))
                .Returns(Task.CompletedTask);
            context.DetailRepository
                .Setup(repository => repository.UpdateAsync(replacement, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("update-detail"))
                .Returns(Task.CompletedTask);
            context.AuditService
                .Setup(service => service.LogRequiredAsync(
                    nameof(StockMovementDetail), replacement.Id, "Update", existing, replacement, 1, "System",
                    "Updated stock movement detail", It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("audit"))
                .Returns(Task.CompletedTask);

            await context.Service.UpdateStockMovementDetailAsync(replacement, CancellationToken.None);

            Assert.Equal(
                new[] { "preflight-detail", "begin", "lock-parent", "lock-detail", "stock:4:7", "stock:9:-10", "update-detail", "audit", "commit" },
                context.Events);
            context.DetailRepository.Verify(repository => repository.GetByIdForUpdateAsync(existing.Id, It.IsAny<CancellationToken>()), Times.Once);
            context.UnitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task DeleteStockMovementDetailAsync_LocksParentAndReversesStockBeforeRequiredAudit()
        {
            var context = new TestContext();
            var movement = new StockMovement { Id = 17, MovementType = "Issue", MovementNo = "MOV-17" };
            var existing = new StockMovementDetail { Id = 31, StockMovementId = movement.Id, ProductId = 9, Quantity = 10 };
            context.DetailRepository
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("preflight-detail"))
                .ReturnsAsync(existing);
            context.MovementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-parent"))
                .ReturnsAsync(movement);
            context.DetailRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-detail"))
                .ReturnsAsync(existing);
            context.ProductRepository
                .Setup(repository => repository.AdjustStockAsync(9, 10, It.IsAny<string>(), 1, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("stock:9:10"))
                .Returns(Task.CompletedTask);
            context.DetailRepository
                .Setup(repository => repository.DeleteAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("delete-detail"))
                .Returns(Task.CompletedTask);
            context.AuditService
                .Setup(service => service.LogRequiredAsync(
                    nameof(StockMovementDetail), existing.Id, "Delete", existing, null, 1, "System",
                    $"Deleted stock movement detail {existing.Id}", It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("audit"))
                .Returns(Task.CompletedTask);

            await context.Service.DeleteStockMovementDetailAsync(existing.Id, CancellationToken.None);

            Assert.Equal(
                new[] { "preflight-detail", "begin", "lock-parent", "lock-detail", "stock:9:10", "delete-detail", "audit", "commit" },
                context.Events);
            context.UnitOfWork.Verify(work => work.CommitAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData("Add", "Sale")]
        [InlineData("Update", "Purchase")]
        [InlineData("Delete", "Return")]
        [InlineData("Add", "Opening")]
        [InlineData("Update", "TransferIn")]
        [InlineData("Delete", "Expired")]
        public async Task DetailMutation_SourceManagedOrUnsupportedMovementTypeFailsClosed(
            string operation,
            string movementType)
        {
            var context = new TestContext();
            var movement = new StockMovement { Id = 17, MovementType = movementType, MovementNo = "MOV-17" };
            var existing = new StockMovementDetail { Id = 31, StockMovementId = movement.Id, ProductId = 9, Quantity = 10 };
            context.DetailRepository
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("preflight-detail"))
                .ReturnsAsync(existing);
            context.MovementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-parent"))
                .ReturnsAsync(movement);

            var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                if (operation == "Add")
                {
                    await context.Service.AddStockMovementDetailAsync(
                        new StockMovementDetail { StockMovementId = movement.Id, ProductId = 9, Quantity = 2 },
                        CancellationToken.None);
                }
                else if (operation == "Update")
                {
                    await context.Service.UpdateStockMovementDetailAsync(
                        new StockMovementDetail { Id = existing.Id, StockMovementId = movement.Id, ProductId = 9, Quantity = 2 },
                        CancellationToken.None);
                }
                else
                {
                    await context.Service.DeleteStockMovementDetailAsync(existing.Id, CancellationToken.None);
                }
            });

            Assert.Contains(movementType == "Sale" || movementType == "Purchase" || movementType == "Return"
                ? "source document"
                : "no explicit product stock effect rule", failure.Message.ToLowerInvariant());
            Assert.Equal(operation == "Add"
                    ? new[] { "begin", "lock-parent", "rollback" }
                    : new[] { "preflight-detail", "begin", "lock-parent", "rollback" },
                context.Events);
            context.DetailRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            context.DetailRepository.Verify(repository => repository.UpdateAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Never);
            context.DetailRepository.Verify(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            context.ProductRepository.Verify(repository => repository.AdjustStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
            context.AuditService.Verify(service => service.LogRequiredAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
            context.UnitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            context.UnitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("Add")]
        [InlineData("Update")]
        [InlineData("Delete")]
        public async Task DetailMutation_RequiredAuditFailureRollsBackAllEarlierWrites(string operation)
        {
            var context = new TestContext();
            var movement = new StockMovement { Id = 17, MovementType = "Receive", MovementNo = "MOV-17" };
            var existing = new StockMovementDetail { Id = 31, StockMovementId = movement.Id, ProductId = 9, Quantity = 10 };
            var replacement = new StockMovementDetail { Id = existing.Id, StockMovementId = movement.Id, ProductId = 4, Quantity = 7 };

            context.DetailRepository
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("preflight-detail"))
                .ReturnsAsync(existing);
            context.MovementRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(movement.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-parent"))
                .ReturnsAsync(movement);
            context.DetailRepository
                .Setup(repository => repository.GetByIdForUpdateAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("lock-detail"))
                .ReturnsAsync(existing);
            context.DetailRepository
                .Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("add-detail"))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) => detail);
            context.DetailRepository
                .Setup(repository => repository.UpdateAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("update-detail"))
                .Returns(Task.CompletedTask);
            context.DetailRepository
                .Setup(repository => repository.DeleteAsync(existing.Id, It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("delete-detail"))
                .Returns(Task.CompletedTask);
            context.ProductRepository
                .Setup(repository => repository.AdjustStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), 1, It.IsAny<CancellationToken>()))
                .Callback<int, int, string, int, CancellationToken>((productId, delta, _, _, _) => context.Events.Add($"stock:{productId}:{delta}"))
                .Returns(Task.CompletedTask);
            context.AuditService
                .Setup(service => service.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Callback(() => context.Events.Add("audit"))
                .ThrowsAsync(new InvalidOperationException("Injected detail audit failure."));

            var failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                if (operation == "Add")
                {
                    await context.Service.AddStockMovementDetailAsync(
                        new StockMovementDetail { StockMovementId = movement.Id, ProductId = 9, Quantity = 2 },
                        CancellationToken.None);
                }
                else if (operation == "Update")
                {
                    await context.Service.UpdateStockMovementDetailAsync(replacement, CancellationToken.None);
                }
                else
                {
                    await context.Service.DeleteStockMovementDetailAsync(existing.Id, CancellationToken.None);
                }
            });

            Assert.Equal("Injected detail audit failure.", failure.Message);
            var expectedEvents = operation switch
            {
                "Add" => new[] { "begin", "lock-parent", "add-detail", "stock:9:2", "audit", "rollback" },
                "Update" => new[] { "preflight-detail", "begin", "lock-parent", "lock-detail", "stock:4:7", "stock:9:-10", "update-detail", "audit", "rollback" },
                _ => new[] { "preflight-detail", "begin", "lock-parent", "lock-detail", "stock:9:-10", "delete-detail", "audit", "rollback" }
            };
            Assert.Equal(expectedEvents, context.Events);
            context.UnitOfWork.Verify(work => work.RollbackAsync(CancellationToken.None), Times.Once);
            context.UnitOfWork.Verify(work => work.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private sealed class TestContext
        {
            public List<string> Events { get; } = new();
            public Mock<IStockMovementRepository> MovementRepository { get; } = new();
            public Mock<IStockMovementDetailRepository> DetailRepository { get; } = new();
            public Mock<IProductRepository> ProductRepository { get; } = new();
            public Mock<IAuditService> AuditService { get; } = new();
            public Mock<IUnitOfWork> UnitOfWork { get; }
            public InventoryService Service { get; }

            public TestContext()
            {
                UnitOfWork = new Mock<IUnitOfWork>();
                UnitOfWork
                    .Setup(work => work.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                    .Callback(() => Events.Add("begin"))
                    .Returns(Task.CompletedTask);
                UnitOfWork
                    .Setup(work => work.CommitAsync(It.IsAny<CancellationToken>()))
                    .Callback(() => Events.Add("commit"))
                    .Returns(Task.CompletedTask);
                UnitOfWork
                    .Setup(work => work.RollbackAsync(It.IsAny<CancellationToken>()))
                    .Callback(() => Events.Add("rollback"))
                    .Returns(Task.CompletedTask);

                Service = new InventoryService(
                    MovementRepository.Object,
                    DetailRepository.Object,
                    Mock.Of<IAssemblyRepository>(),
                    Mock.Of<IAssemblyDetailRepository>(),
                    ProductRepository.Object,
                    Mock.Of<IStockTransferRepository>(),
                    Mock.Of<IStockTransferDetailRepository>(),
                    AuditService.Object,
                    UnitOfWork.Object);
            }
        }
    }
}
