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
    public sealed class SaleTempServiceTests
    {
        private readonly Mock<ISaleTempRepository> _drafts = new();
        private readonly Mock<ISaleTempDetailRepository> _details = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IAuditService> _audit = new();
        private readonly Mock<IUserSession> _userSession = new();

        public SaleTempServiceTests()
        {
            _unitOfWork.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _audit.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _userSession.SetupGet(session => session.CurrentUser)
                .Returns(new User { Id = 23, Username = "leo", FullName = "Leo" });
        }

        [Fact]
        public async Task SaveDraftWithDetailsAsync_NewDraft_PersistsLinesAndFinancialTotalsAtomically()
        {
            _drafts.Setup(repository => repository.AddAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SaleTemp draft, CancellationToken _) =>
                {
                    draft.Id = 17;
                    return draft;
                });
            var persistedLines = new List<SaleTempDetail>();
            _details.Setup(repository => repository.AddAsync(It.IsAny<SaleTempDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SaleTempDetail detail, CancellationToken _) =>
                {
                    persistedLines.Add(detail);
                    return detail;
                });

            var draft = new SaleTemp { CustomerId = 9, CustomerName = "Customer" };
            var saved = await CreateService().SaveDraftWithDetailsAsync(draft, new[]
            {
                new SaleTempDetail { ProductId = 2, Quantity = 2, UnitPrice = 10.005m, DiscountAmount = 1m, TaxAmount = 0.90m },
                new SaleTempDetail { ProductId = 3, Quantity = 1, UnitPrice = 4.99m, TaxAmount = 0.45m }
            });

            Assert.Equal(17, saved.Id);
            Assert.Equal("Draft", saved.Status);
            Assert.Equal(23, saved.CreatedByUserId);
            Assert.Equal(24.99m, saved.TotalAmount);
            Assert.Equal(1m, saved.DiscountAmount);
            Assert.Equal(1.35m, saved.TaxAmount);
            Assert.Equal(25.34m, saved.NetAmount);
            Assert.Equal(new[] { 2, 3 }, persistedLines.Select(line => line.ProductId));
            Assert.All(persistedLines, line => Assert.Equal(saved.Id, line.SaleTempId));
            Assert.Equal(10m, persistedLines[0].UnitPrice);
            Assert.Equal(19.90m, persistedLines[0].LineTotal);
            Assert.Equal(5.44m, persistedLines[1].LineTotal);
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(SaleTemp), 17, "Create",
                It.IsAny<object?>(), It.IsAny<object?>(), 23, "Leo", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task SaveDraftWithDetailsAsync_ExistingDraft_ReplacesLinesAndPreservesCreator()
        {
            _drafts.Setup(repository => repository.GetByIdAsync(11, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaleTemp { Id = 11, CustomerId = 9, Status = "Active", CreatedByUserId = 5 });
            _drafts.Setup(repository => repository.UpdateAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _details.Setup(repository => repository.DeleteBySaleTempIdAsync(11, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _details.Setup(repository => repository.AddAsync(It.IsAny<SaleTempDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SaleTempDetail detail, CancellationToken _) => detail);
            var draft = new SaleTemp { Id = 11, CustomerId = 9, CustomerName = "Customer" };

            var saved = await CreateService().SaveDraftWithDetailsAsync(draft, new[]
            {
                new SaleTempDetail { ProductId = 4, Quantity = 3, UnitPrice = 12m }
            });

            Assert.Equal(11, saved.Id);
            Assert.Equal(5, saved.CreatedByUserId);
            Assert.Equal("Draft", saved.Status);
            Assert.Equal(36m, saved.TotalAmount);
            Assert.Equal(36m, saved.NetAmount);
            _details.Verify(repository => repository.DeleteBySaleTempIdAsync(11, It.IsAny<CancellationToken>()), Times.Once);
            _details.Verify(repository => repository.AddAsync(It.Is<SaleTempDetail>(line =>
                line.SaleTempId == 11 && line.ProductId == 4 && line.Quantity == 3), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task SaveDraftWithDetailsAsync_DetailInsertFails_RollsBackHeaderAndDoesNotCommit()
        {
            _drafts.Setup(repository => repository.AddAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((SaleTemp draft, CancellationToken _) =>
                {
                    draft.Id = 19;
                    return draft;
                });
            _details.Setup(repository => repository.AddAsync(It.IsAny<SaleTempDetail>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Detail insert failed."));

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().SaveDraftWithDetailsAsync(
                new SaleTemp { CustomerId = 9 },
                new[] { new SaleTempDetail { ProductId = 2, Quantity = 1, UnitPrice = 10m } }));

            Assert.Equal("Detail insert failed.", exception.Message);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _audit.Verify(audit => audit.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task SaveDraftWithDetailsAsync_ExistingDraftLineInsertFails_RollsBackLineReplacement()
        {
            _drafts.Setup(repository => repository.GetByIdAsync(21, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaleTemp { Id = 21, CustomerId = 9, Status = "Draft", CreatedByUserId = 5 });
            _drafts.Setup(repository => repository.UpdateAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _details.Setup(repository => repository.DeleteBySaleTempIdAsync(21, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _details.Setup(repository => repository.AddAsync(It.IsAny<SaleTempDetail>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Replacement line insert failed."));

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().SaveDraftWithDetailsAsync(
                new SaleTemp { Id = 21, CustomerId = 9 },
                new[] { new SaleTempDetail { ProductId = 3, Quantity = 2, UnitPrice = 7m } }));

            _drafts.Verify(repository => repository.UpdateAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()), Times.Once);
            _details.Verify(repository => repository.DeleteBySaleTempIdAsync(21, It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _audit.Verify(audit => audit.LogRequiredAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object?>(), It.IsAny<object?>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_DraftExists_DeletesDetailsAndHeaderInOneAuditedTransaction()
        {
            _drafts.Setup(repository => repository.GetByIdAsync(13, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaleTemp { Id = 13, CustomerId = 9, Status = "Draft" });
            _details.Setup(repository => repository.DeleteBySaleTempIdAsync(13, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _drafts.Setup(repository => repository.DeleteAsync(13, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await CreateService().DeleteAsync(13);

            _details.Verify(repository => repository.DeleteBySaleTempIdAsync(13, It.IsAny<CancellationToken>()), Times.Once);
            _drafts.Verify(repository => repository.DeleteAsync(13, It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(audit => audit.LogRequiredAsync(nameof(SaleTemp), 13, "Delete",
                It.IsAny<object?>(), null, 23, "Leo", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_DetailCleanupFails_DoesNotDeleteHeaderAndRollsBack()
        {
            _drafts.Setup(repository => repository.GetByIdAsync(13, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new SaleTemp { Id = 13, CustomerId = 9, Status = "Draft" });
            _details.Setup(repository => repository.DeleteBySaleTempIdAsync(13, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("Detail cleanup failed."));

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().DeleteAsync(13));

            _drafts.Verify(repository => repository.DeleteAsync(13, It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteWithinTransactionAsync_RequiresAnActiveTransaction()
        {
            var failure = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().DeleteWithinTransactionAsync(13));

            Assert.Contains("active Unit-of-Work transaction", failure.Message, StringComparison.Ordinal);
            _unitOfWork.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
            _drafts.Verify(repository => repository.GetByIdAsync(13, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task SaveDraftWithDetailsAsync_EmptyLines_RejectsWithoutStartingTransaction()
        {
            await Assert.ThrowsAsync<ValidationException>(() => CreateService().SaveDraftWithDetailsAsync(
                new SaleTemp { CustomerId = 9 }, Array.Empty<SaleTempDetail>()));

            _unitOfWork.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _drafts.Verify(repository => repository.AddAsync(It.IsAny<SaleTemp>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        private SaleTempService CreateService()
            => new(_drafts.Object, _details.Object, _unitOfWork.Object, _audit.Object, _userSession.Object);
    }
}
