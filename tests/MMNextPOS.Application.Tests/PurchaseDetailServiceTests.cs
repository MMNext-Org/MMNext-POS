using System;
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
    public class PurchaseDetailServiceTests
    {
        private readonly Mock<IPurchaseDetailRepository> _repoMock = new();
        private readonly Mock<IPurchaseService> _purchaseServiceMock = new();

        private IPurchaseDetailService CreateService() => new PurchaseDetailService(_repoMock.Object, _purchaseServiceMock.Object);

        private static PurchaseDetail NewDetail(int id = 1, int purchaseId = 10, int productId = 100, int quantity = 2) => new()
        {
            Id = id,
            PurchaseId = purchaseId,
            ProductId = productId,
            Quantity = quantity,
            UnitPrice = 10m,
            LineTotal = quantity * 10m
        };

        [Fact]
        public void Constructor_NullRepo_ThrowsArgumentNullException() =>
            Assert.Throws<ArgumentNullException>(() => new PurchaseDetailService(null!, _purchaseServiceMock.Object));

        [Fact]
        public void Constructor_NullPurchaseService_ThrowsArgumentNullException() =>
            Assert.Throws<ArgumentNullException>(() => new PurchaseDetailService(_repoMock.Object, null!));

        [Fact]
        public async Task AddAsync_DelegatesToGuardedPurchaseAggregate()
        {
            var detail = NewDetail();
            _purchaseServiceMock.Setup(service => service.AddPurchaseDetailAsync(detail, It.IsAny<CancellationToken>()))
                .ReturnsAsync(detail);

            var result = await CreateService().AddAsync(detail);

            Assert.Same(detail, result);
            _purchaseServiceMock.Verify(service => service.AddPurchaseDetailAsync(detail, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(repository => repository.AddAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_DelegatesToGuardedPurchaseAggregate()
        {
            var detail = NewDetail();
            _purchaseServiceMock.Setup(service => service.UpdatePurchaseDetailAsync(detail, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await CreateService().UpdateAsync(detail);

            _purchaseServiceMock.Verify(service => service.UpdatePurchaseDetailAsync(detail, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(repository => repository.UpdateAsync(It.IsAny<PurchaseDetail>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteAsync_DelegatesToGuardedPurchaseAggregate()
        {
            _purchaseServiceMock.Setup(service => service.DeletePurchaseDetailAsync(5, It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            await CreateService().DeleteAsync(5);

            _purchaseServiceMock.Verify(service => service.DeletePurchaseDetailAsync(5, It.IsAny<CancellationToken>()), Times.Once);
            _repoMock.Verify(repository => repository.DeleteAsync(5, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetByIdAsync_PassesThroughToRepo()
        {
            var detail = NewDetail(3);
            _repoMock.Setup(repository => repository.GetByIdAsync(3, It.IsAny<CancellationToken>())).ReturnsAsync(detail);

            var result = await CreateService().GetByIdAsync(3);

            Assert.Same(detail, result);
        }

        [Fact]
        public async Task GetByPurchaseIdAsync_FiltersByPurchaseId()
        {
            var expected = new List<PurchaseDetail>
            {
                NewDetail(1, purchaseId: 10),
                NewDetail(2, purchaseId: 10)
            };
            using var cancellationSource = new CancellationTokenSource();
            var cancellationToken = cancellationSource.Token;
            _repoMock.Setup(repository => repository.GetByPurchaseIdAsync(10, cancellationToken))
                .ReturnsAsync(expected);

            var result = await CreateService().GetByPurchaseIdAsync(10, cancellationToken);

            Assert.Same(expected, result);
            _repoMock.Verify(repository => repository.GetByPurchaseIdAsync(10, cancellationToken), Times.Once);
            _repoMock.Verify(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
