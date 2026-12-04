using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class StockMovementServiceTests
    {
        [Fact]
        public async Task AddPurchaseReturnIssueMovementAsync_PersistsOutgoingSupplierAndSourceLineReferences()
        {
            var movementRepository = new Mock<IStockMovementRepository>();
            var detailRepository = new Mock<IStockMovementDetailRepository>();
            StockMovement? savedHeader = null;
            StockMovementDetail? savedDetail = null;
            movementRepository.Setup(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovement movement, CancellationToken _) =>
                {
                    movement.Id = 71;
                    savedHeader = movement;
                    return movement;
                });
            detailRepository.Setup(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((StockMovementDetail detail, CancellationToken _) =>
                {
                    savedDetail = detail;
                    return detail;
                });

            var service = new StockMovementService(movementRepository.Object, detailRepository.Object);
            var returnOrder = new PurchaseReturn
            {
                Id = 17,
                ReturnNo = "PR-17",
                PurchaseId = 44,
                SupplierId = 3
            };

            var result = await service.AddPurchaseReturnIssueMovementAsync(
                returnOrder,
                sourcePurchaseDetailId: 60,
                productId: 9,
                quantity: 2,
                unitCost: 12.50m,
                locationId: 5,
                createdByUserId: 7);

            Assert.Equal(71, result.Id);
            Assert.NotNull(savedHeader);
            Assert.Equal("Issue", savedHeader!.MovementType);
            Assert.Equal("PURCHASE_RETURN", savedHeader.ReasonCode);
            Assert.Equal(3, savedHeader.SupplierId);
            Assert.Equal(17, savedHeader.ReferenceId);
            Assert.Equal("PurchaseReturn", savedHeader.ReferenceType);
            Assert.Equal(9, savedHeader.ProductId);
            Assert.Equal(2, savedHeader.Quantity);
            Assert.Equal(5, savedHeader.LocationId);
            Assert.Equal(7, savedHeader.CreatedByUserId);

            Assert.NotNull(savedDetail);
            Assert.Equal(71, savedDetail!.StockMovementId);
            Assert.Equal(9, savedDetail.ProductId);
            Assert.Equal(2, savedDetail.Quantity);
            Assert.Equal(12.50m, savedDetail.UnitCost);
            Assert.Equal(25m, savedDetail.LineTotal);
            Assert.Equal(5, savedDetail.LocationId);
            Assert.Equal(60, savedDetail.ReferenceDetailId);
            Assert.Contains("source purchase detail 60", savedDetail.Notes);
            movementRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovement>(), It.IsAny<CancellationToken>()), Times.Once);
            detailRepository.Verify(repository => repository.AddAsync(It.IsAny<StockMovementDetail>(), It.IsAny<CancellationToken>()), Times.Once);
        }
    }
}
