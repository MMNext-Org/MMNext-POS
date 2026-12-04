using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    public class PurchaseReturnServiceTests
    {
        private readonly Mock<IPurchaseReturnRepository> _returnRepo = new();
        private readonly Mock<IPurchaseReturnDetailRepository> _returnDetailRepo = new();
        private readonly Mock<IPurchaseRepository> _purchaseRepo = new();
        private readonly Mock<IPurchaseDetailRepository> _purchaseDetailRepo = new();
        private readonly Mock<IProductRepository> _productRepo = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IStockMovementService> _stockMovement = new();
        private readonly Mock<IAuditService> _audit = new();
        private readonly Mock<IReturnNumberGenerator> _returnNumberGenerator = new();
        private readonly Mock<IUserSession> _session = new();
        private readonly List<PurchaseDetail> _sourceLines = new();
        private int _nextReturnId = 100;
        private int _nextReturnDetailId = 200;

        public PurchaseReturnServiceTests()
        {
            _session.SetupGet(session => session.CurrentUser)
                .Returns(new User { Id = 7, Username = "manager-7", FullName = "Manager Seven" });
            _session.SetupGet(session => session.IsAuthenticated).Returns(true);
            _session.Setup(session => session.HasRole("Admin")).Returns(false);
            _session.Setup(session => session.HasRole("Manager")).Returns(true);
            _returnNumberGenerator.Setup(generator => generator.NextAsync("PR", It.IsAny<CancellationToken>()))
                .ReturnsAsync("PR-2026-000001");

            _unitOfWork.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

            _purchaseRepo.Setup(repository => repository.GetByIdForUpdateAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Purchase { Id = id, SupplierId = 3, LocationId = 5 });
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 60,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 10,
                ReceivedQuantity = 8,
                UnitPrice = 12.50m,
                LineTotal = 125m
            });
            _purchaseDetailRepo.Setup(repository => repository.GetByPurchaseIdForUpdateAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => _sourceLines.ToArray());

            _returnRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseReturn>());
            _returnDetailRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseReturnDetail>());
            _returnDetailRepo.Setup(repository => repository.GetByPurchaseReturnIdForUpdateAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<PurchaseReturnDetail>());

            _returnRepo.Setup(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseReturn value, CancellationToken _) =>
                {
                    value.Id = ++_nextReturnId;
                    return value;
                });
            _returnRepo.Setup(repository => repository.UpdateAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _returnRepo.Setup(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _returnDetailRepo.Setup(repository => repository.AddAsync(It.IsAny<PurchaseReturnDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseReturnDetail value, CancellationToken _) =>
                {
                    value.Id = ++_nextReturnDetailId;
                    return value;
                });
            _returnDetailRepo.Setup(repository => repository.UpdateAsync(It.IsAny<PurchaseReturnDetail>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _returnDetailRepo.Setup(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _productRepo.Setup(repository => repository.TryDecrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _stockMovement.Setup(movement => movement.AddPurchaseReturnIssueMovementAsync(
                    It.IsAny<PurchaseReturn>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(),
                    It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new StockMovement { Id = 1 });
            _audit.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        private PurchaseReturnService CreateService() => new(
            _returnRepo.Object,
            _returnDetailRepo.Object,
            _purchaseRepo.Object,
            _purchaseDetailRepo.Object,
            _productRepo.Object,
            _unitOfWork.Object,
            _stockMovement.Object,
            _audit.Object,
            _returnNumberGenerator.Object,
            _session.Object);

        private static PurchaseReturn NewHeader(int id = 0, string status = "Active") => new()
        {
            Id = id,
            ReturnNo = id == 0 ? "PR-NEW" : $"PR-{id}",
            PurchaseId = 44,
            SupplierId = 3,
            ReturnDate = new DateTime(2026, 12, 1),
            Status = status
        };

        private static PurchaseReturnDetail NewReturnDetail(int id = 24, int quantity = 5, int received = 0) => new()
        {
            Id = id,
            PurchaseReturnId = 17,
            ProductId = 9,
            Quantity = quantity,
            ReceivedQuantity = received,
            UnitPrice = 12.50m,
            LineTotal = quantity * 12.50m
        };

        private void SetupExistingReturn(PurchaseReturn header, params PurchaseReturnDetail[] details)
        {
            _returnRepo.Setup(repository => repository.GetByIdForUpdateAsync(header.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(header);
            _returnDetailRepo.Setup(repository => repository.GetByPurchaseReturnIdForUpdateAsync(header.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(details);
        }

        private void SetDiscountedTaxedSourceLine()
        {
            _sourceLines.Clear();
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 60,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 3,
                ReceivedQuantity = 3,
                UnitPrice = 10m,
                DiscountAmount = 1m,
                TaxAmount = 0.02m,
                LineTotal = 29.02m
            });
        }

        private void SetupAuditFailure()
        {
            _audit.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("required audit store unavailable"));
        }

        [Fact]
        public async Task CreatePurchaseReturn_UsesSourceCostAndDoesNotMoveStockUntilReceipt()
        {
            var result = await CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 3, UnitPrice = 999m } });

            Assert.Equal(101, result.Id);
            Assert.Equal("PR-2026-000001", result.ReturnNo);
            Assert.Equal(3, result.SupplierId);
            Assert.Equal(37.50m, result.TotalAmount);
            Assert.Equal("Active", result.Status);
            Assert.Single(result.PurchaseReturnDetails);
            Assert.Equal(12.50m, result.PurchaseReturnDetails.Single().UnitPrice);
            Assert.Equal(0, result.PurchaseReturnDetails.Single().ReceivedQuantity);
            _productRepo.Verify(repository => repository.TryDecrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                It.IsAny<PurchaseReturn>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _audit.Verify(audit => audit.LogRequiredAsync(
                nameof(PurchaseReturn), 101, "Create", null, It.IsAny<object>(), 7, "manager-7",
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _returnNumberGenerator.Verify(generator => generator.NextAsync("PR", It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseReturn_PartialReturnUsesStoredDiscountedAndTaxedSourceLineValue()
        {
            SetDiscountedTaxedSourceLine();

            var result = await CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 2 } });

            var detail = Assert.Single(result.PurchaseReturnDetails);
            Assert.Equal(19.35m, detail.LineTotal);
            Assert.Equal(detail.LineTotal, result.TotalAmount);
            Assert.NotEqual(detail.Quantity * detail.UnitPrice, detail.LineTotal);
        }

        [Fact]
        public async Task CreatePurchaseReturn_FullSourceQuantityUsesExactStoredLineTotal()
        {
            SetDiscountedTaxedSourceLine();

            var result = await CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 3 } });

            var detail = Assert.Single(result.PurchaseReturnDetails);
            Assert.Equal(29.02m, detail.LineTotal);
            Assert.Equal(29.02m, result.TotalAmount);
        }

        [Fact]
        public async Task CreatePurchaseReturn_MultipleReturnsAllocateRoundingRemainderWithoutDrift()
        {
            SetDiscountedTaxedSourceLine();
            var service = CreateService();
            var savedHeaders = new List<PurchaseReturn>();
            var savedDetails = new List<PurchaseReturnDetail>();
            var expectedLineTotals = new[] { 9.67m, 9.68m, 9.67m };
            var cumulativeLineTotal = 0m;

            foreach (var expectedLineTotal in expectedLineTotals)
            {
                _returnRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(savedHeaders.ToArray());
                _returnDetailRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                    .ReturnsAsync(savedDetails.ToArray());

                var result = await service.CreatePurchaseReturnAsync(
                    NewHeader(),
                    new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 1 } });
                var detail = Assert.Single(result.PurchaseReturnDetails);
                Assert.Equal(expectedLineTotal, detail.LineTotal);

                savedHeaders.Add(result);
                savedDetails.Add(detail);
                cumulativeLineTotal += detail.LineTotal;
                Assert.True(cumulativeLineTotal <= 29.02m);
            }

            Assert.Equal(29.02m, cumulativeLineTotal);
        }

        [Fact]
        public async Task CreatePurchaseReturn_AuditSnapshotIncludesEachLineIdentityAndAmounts()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 10,
                Quantity = 5,
                ReceivedQuantity = 4,
                UnitPrice = 7.25m,
                LineTotal = 36.25m
            });

            await CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[]
                {
                    new PurchaseReturnDetail { ProductId = 9, Quantity = 3 },
                    new PurchaseReturnDetail { ProductId = 10, Quantity = 2 }
                });

            var createAudit = Assert.Single(_audit.Invocations, invocation =>
                invocation.Method.Name == nameof(IAuditService.LogRequiredAsync)
                && string.Equals(invocation.Arguments[2] as string, "Create", StringComparison.Ordinal));
            var lines = GetAuditLines(createAudit.Arguments[4]);

            Assert.Equal(2, lines.Count);
            AssertAuditLine(lines[0], 201, 9, 3, 0, 12.50m, 37.50m);
            AssertAuditLine(lines[1], 202, 10, 2, 0, 7.25m, 14.50m);
        }

        [Fact]
        public async Task ReceivePurchaseReturn_AuditSnapshotsCaptureLineAndCumulativeQuantityChanges()
        {
            var header = NewHeader(17);
            var detail = NewReturnDetail(quantity: 5, received: 0);
            SetupExistingReturn(header, detail);

            await CreateService().ReceivePurchaseReturnAsync(17, new[] { (detail.Id, 2) });

            var receiveAudit = Assert.Single(_audit.Invocations, invocation =>
                invocation.Method.Name == nameof(IAuditService.LogRequiredAsync)
                && string.Equals(invocation.Arguments[2] as string, "Receive", StringComparison.Ordinal));
            var oldLine = Assert.Single(GetAuditLines(receiveAudit.Arguments[3]));
            var newLine = Assert.Single(GetAuditLines(receiveAudit.Arguments[4]));

            AssertAuditLine(oldLine, 24, 9, 5, 0, 12.50m, 62.50m);
            AssertAuditLine(newLine, 24, 9, 5, 2, 12.50m, 62.50m);
        }

        [Fact]
        public async Task CreatePurchaseReturn_RejectsQuantityAboveReceivedBalanceAndRollsBack()
        {
            await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 9 } }));

            _returnRepo.Verify(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseReturn_PersistsExactSourceLineAndReservesByLineForDuplicateProducts()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 6,
                ReceivedQuantity = 4,
                UnitPrice = 17.25m,
                LineTotal = 103.50m
            });
            _returnRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new PurchaseReturn { Id = 90, PurchaseId = 44, Status = "Active" } });
            _returnDetailRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseReturnDetail
                    {
                        Id = 91,
                        PurchaseReturnId = 90,
                        PurchaseDetailId = 60,
                        ProductId = 9,
                        Quantity = 8
                    }
                });

            var result = await CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { PurchaseDetailId = 61, ProductId = 9, Quantity = 4 } });

            var savedDetail = Assert.Single(result.PurchaseReturnDetails);
            Assert.Equal(61, savedDetail.PurchaseDetailId);
            Assert.Equal(17.25m, savedDetail.UnitPrice);
            Assert.Equal(69m, savedDetail.LineTotal);

            var createAudit = Assert.Single(_audit.Invocations, invocation =>
                invocation.Method.Name == nameof(IAuditService.LogRequiredAsync)
                && string.Equals(invocation.Arguments[2] as string, "Create", StringComparison.Ordinal));
            var auditLine = Assert.Single(GetAuditLines(createAudit.Arguments[4]));
            Assert.Equal(61, auditLine!["PurchaseDetailId"]!.GetValue<int>());
        }

        [Fact]
        public async Task CreatePurchaseReturn_RejectsReservationOverflowOnExactSourceLine()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 6,
                ReceivedQuantity = 4,
                UnitPrice = 17.25m
            });
            _returnRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new PurchaseReturn { Id = 90, PurchaseId = 44, Status = "Active" } });
            _returnDetailRepo.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseReturnDetail
                    {
                        Id = 91,
                        PurchaseReturnId = 90,
                        PurchaseDetailId = 61,
                        ProductId = 9,
                        Quantity = 3
                    }
                });

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { PurchaseDetailId = 61, ProductId = 9, Quantity = 2 } }));

            _returnRepo.Verify(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseReturn_RejectsAmbiguousProductSourceWithoutPersistedLineLink()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 1,
                ReceivedQuantity = 1,
                UnitPrice = 13m
            });

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 1 } }));

            Assert.Contains("multiple lines", exception.Message, StringComparison.OrdinalIgnoreCase);
            _returnRepo.Verify(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(999, 9)]
        [InlineData(60, 10)]
        public async Task CreatePurchaseReturn_RejectsInvalidOrProductMismatchedSourceLine(int purchaseDetailId, int productId)
        {
            await Assert.ThrowsAsync<ValidationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { PurchaseDetailId = purchaseDetailId, ProductId = productId, Quantity = 1 } }));

            _returnRepo.Verify(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false, false, false)]
        [InlineData(true, false, false)]
        public async Task CreatePurchaseReturn_RejectsUnauthenticatedOrUnauthorizedDirectCall(bool authenticated, bool admin, bool manager)
        {
            _session.SetupGet(session => session.IsAuthenticated).Returns(authenticated);
            _session.Setup(session => session.HasRole("Admin")).Returns(admin);
            _session.Setup(session => session.HasRole("Manager")).Returns(manager);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 1 } }));

            _unitOfWork.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Never);
            _returnRepo.Verify(repository => repository.AddAsync(It.IsAny<PurchaseReturn>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseReturn_DeductsOnlyCumulativeDeltaAndReplayDoesNotRepeatWrites()
        {
            var header = NewHeader(17);
            var detail = NewReturnDetail(received: 0);
            SetupExistingReturn(header, detail);

            var service = CreateService();
            var first = await service.ReceivePurchaseReturnAsync(17, new[] { (detail.Id, 2) });
            var replay = await service.ReceivePurchaseReturnAsync(17, new[] { (detail.Id, 2) });

            Assert.Equal("PartiallyReceived", first.Status);
            Assert.Equal("PartiallyReceived", replay.Status);
            Assert.Equal(2, detail.ReceivedQuantity);
            _productRepo.Verify(repository => repository.TryDecrementStockAsync(9, 2, 7,
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                header, 60, 9, 2, 12.50m, 5, 7, It.IsAny<CancellationToken>()), Times.Once);
            _audit.Verify(audit => audit.LogRequiredAsync(
                nameof(PurchaseReturn), 17, "Receive", It.IsAny<object>(), It.IsAny<object>(), 7,
                "manager-7", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Fact]
        public async Task ReceivePurchaseReturn_UsesExactSourceLineWhenProductHasDuplicatePurchaseLines()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 4,
                ReceivedQuantity = 3,
                UnitPrice = 18.75m
            });
            var header = NewHeader(17);
            var detail = NewReturnDetail(quantity: 2, received: 0);
            detail.PurchaseDetailId = 61;
            SetupExistingReturn(header, detail);

            await CreateService().ReceivePurchaseReturnAsync(17, new[] { (detail.Id, 1) });

            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                header, 61, 9, 1, 18.75m, 5, 7, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ReceivePurchaseReturn_RejectsAmbiguousLegacyLineWithoutSourceId()
        {
            _sourceLines.Add(new PurchaseDetail
            {
                Id = 61,
                PurchaseId = 44,
                ProductId = 9,
                Quantity = 4,
                ReceivedQuantity = 3,
                UnitPrice = 18.75m
            });
            var header = NewHeader(17);
            SetupExistingReturn(header, NewReturnDetail(quantity: 2, received: 0));

            var exception = await Assert.ThrowsAsync<ValidationException>(
                () => CreateService().ReceivePurchaseReturnAsync(17, new[] { (24, 1) }));

            Assert.Contains("multiple lines", exception.Message, StringComparison.OrdinalIgnoreCase);
            _productRepo.Verify(repository => repository.TryDecrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                It.IsAny<PurchaseReturn>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseReturn_RejectsUnknownDetailIdAndDoesNotChangeStock()
        {
            var header = NewHeader(17);
            SetupExistingReturn(header, NewReturnDetail());

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().ReceivePurchaseReturnAsync(17, new[] { (999, 1) }));

            _productRepo.Verify(repository => repository.TryDecrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                It.IsAny<PurchaseReturn>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<decimal>(),
                It.IsAny<int?>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Theory]
        [InlineData(2, 1)]
        [InlineData(0, 6)]
        public async Task ReceivePurchaseReturn_RejectsDecreasedOrOverPlannedCumulativeQuantity(int alreadyReceived, int requested)
        {
            var header = NewHeader(17, alreadyReceived > 0 ? "PartiallyReceived" : "Active");
            SetupExistingReturn(header, NewReturnDetail(quantity: 5, received: alreadyReceived));

            await Assert.ThrowsAsync<ValidationException>(() => CreateService().ReceivePurchaseReturnAsync(17, new[] { (24, requested) }));

            _productRepo.Verify(repository => repository.TryDecrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ReceivePurchaseReturn_WritesMultipleProductDeltasInStableAscendingOrder()
        {
            _sourceLines.Clear();
            _sourceLines.AddRange(new[]
            {
                new PurchaseDetail { Id = 62, PurchaseId = 44, ProductId = 22, Quantity = 3, ReceivedQuantity = 3, UnitPrice = 22m },
                new PurchaseDetail { Id = 61, PurchaseId = 44, ProductId = 11, Quantity = 3, ReceivedQuantity = 3, UnitPrice = 11m }
            });
            var header = NewHeader(17);
            var details = new[]
            {
                new PurchaseReturnDetail { Id = 24, PurchaseReturnId = 17, ProductId = 22, Quantity = 1, UnitPrice = 22m },
                new PurchaseReturnDetail { Id = 25, PurchaseReturnId = 17, ProductId = 11, Quantity = 1, UnitPrice = 11m }
            };
            SetupExistingReturn(header, details);
            var decrementedProductIds = new List<int>();
            _productRepo.Setup(repository => repository.TryDecrementStockAsync(
                    It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<int, int, int, string, CancellationToken>((productId, _, _, _, _) => decrementedProductIds.Add(productId))
                .ReturnsAsync(true);

            await CreateService().ReceivePurchaseReturnAsync(17, new[] { (24, 1), (25, 1) });

            Assert.Equal(new[] { 11, 22 }, decrementedProductIds);
        }

        [Theory]
        [InlineData("Update")]
        [InlineData("Delete")]
        [InlineData("Cancel")]
        public async Task PostedReceiptCannotBeEditedDeletedOrCancelled(string operation)
        {
            var header = NewHeader(17, "PartiallyReceived");
            SetupExistingReturn(header, NewReturnDetail(quantity: 5, received: 1));
            var service = CreateService();

            await Assert.ThrowsAsync<ValidationException>(async () =>
            {
                switch (operation)
                {
                    case "Update":
                        await service.UpdatePurchaseReturnAsync(NewHeader(17), new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 4 } });
                        break;
                    case "Delete":
                        await service.DeleteAsync(17);
                        break;
                    default:
                        await service.CancelPurchaseReturnAsync(17);
                        break;
                }
            });

            _productRepo.Verify(repository => repository.TryIncrementStockAsync(
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task CreatePurchaseReturn_RequiredAuditFailureRollsBackAllWrites()
        {
            SetupAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 2 } }));

            AssertAuditRollback("Create");
        }

        [Fact]
        public async Task UpdatePurchaseReturn_RequiredAuditFailureRollsBackAllWrites()
        {
            var header = NewHeader(17);
            SetupExistingReturn(header);
            SetupAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().UpdatePurchaseReturnAsync(
                NewHeader(17),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 2 } }));

            AssertAuditRollback("Update");
        }

        [Fact]
        public async Task ReceivePurchaseReturn_RequiredAuditFailureRollsBackStockAndMovementWrites()
        {
            var header = NewHeader(17);
            var detail = NewReturnDetail();
            SetupExistingReturn(header, detail);
            SetupAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().ReceivePurchaseReturnAsync(17, new[] { (detail.Id, 2) }));

            AssertAuditRollback("Receive");
            _productRepo.Verify(repository => repository.TryDecrementStockAsync(9, 2, 7,
                It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _stockMovement.Verify(movement => movement.AddPurchaseReturnIssueMovementAsync(
                It.IsAny<PurchaseReturn>(), 60, 9, 2, 12.50m, 5, 7, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeletePurchaseReturn_RequiredAuditFailureRollsBackSoftDeletes()
        {
            var header = NewHeader(17);
            SetupExistingReturn(header, NewReturnDetail());
            SetupAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().DeleteAsync(17));

            AssertAuditRollback("Delete");
            _returnDetailRepo.Verify(repository => repository.DeleteAsync(24, It.IsAny<CancellationToken>()), Times.Once);
            _returnRepo.Verify(repository => repository.DeleteAsync(17, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CancelPurchaseReturn_RequiredAuditFailureRollsBackStatusChange()
        {
            var header = NewHeader(17);
            SetupExistingReturn(header);
            SetupAuditFailure();

            await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CancelPurchaseReturnAsync(17));

            AssertAuditRollback("Cancel");
            _returnRepo.Verify(repository => repository.UpdateAsync(
                It.Is<PurchaseReturn>(value => value.Status == "Cancelled"), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePurchaseReturn_RollbackFailureDoesNotReplaceOriginalException()
        {
            var failure = new InvalidOperationException("required audit failed");
            var rollbackFailure = new InvalidOperationException("rollback failed");
            _audit.Setup(audit => audit.LogRequiredAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object?>(), It.IsAny<object?>(),
                    It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(failure);
            _unitOfWork.Setup(unit => unit.RollbackAsync(CancellationToken.None)).ThrowsAsync(rollbackFailure);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService().CreatePurchaseReturnAsync(
                NewHeader(),
                new[] { new PurchaseReturnDetail { ProductId = 9, Quantity = 1 } }));

            Assert.Same(failure, exception);
            Assert.Same(rollbackFailure, exception.Data["RollbackFailure"]);
        }

        private void AssertAuditRollback(string action)
        {
            _audit.Verify(audit => audit.LogRequiredAsync(
                nameof(PurchaseReturn), It.IsAny<int>(), action, It.IsAny<object?>(), It.IsAny<object?>(),
                7, "manager-7", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        private static IReadOnlyList<JsonNode?> GetAuditLines(object? snapshot)
        {
            Assert.NotNull(snapshot);
            var snapshotNode = JsonSerializer.SerializeToNode(snapshot);
            Assert.NotNull(snapshotNode);
            return Assert.IsType<JsonArray>(snapshotNode!["Lines"]).ToArray();
        }

        private static void AssertAuditLine(
            JsonNode? line,
            int detailId,
            int productId,
            int plannedQuantity,
            int receivedQuantity,
            decimal unitPrice,
            decimal lineTotal)
        {
            Assert.NotNull(line);
            Assert.Equal(detailId, line!["DetailId"]!.GetValue<int>());
            Assert.Equal(productId, line["ProductId"]!.GetValue<int>());
            Assert.Equal(plannedQuantity, line["PlannedQuantity"]!.GetValue<int>());
            Assert.Equal(receivedQuantity, line["ReceivedQuantity"]!.GetValue<int>());
            Assert.Equal(unitPrice, line["UnitPrice"]!.GetValue<decimal>());
            Assert.Equal(lineTotal, line["LineTotal"]!.GetValue<decimal>());
        }
    }
}
