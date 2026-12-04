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
    public class SalesReturnServiceTests
    {
        private readonly Mock<ISalesReturnRepository> _salesReturnRepoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();

        private ISalesReturnService CreateService()
        {
            return new SalesReturnService(_salesReturnRepoMock.Object, _auditServiceMock.Object);
        }

        [Fact]
        public async Task GetAllAsync_ReturnsAllSalesReturns()
        {
            // Arrange
            var returns = new List<SalesReturn>
            {
                new() { Id = 1, ReturnNo = "RET-001", CustomerId = 5, TotalAmount = 100m, Status = "Active" },
                new() { Id = 2, ReturnNo = "RET-002", CustomerId = 7, TotalAmount = 200m, Status = "Active" },
                new() { Id = 3, ReturnNo = "RET-003", CustomerId = 5, TotalAmount = 150m, Status = "Completed" }
            };
            _salesReturnRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                .ReturnsAsync(returns);

            var service = CreateService();

            // Act
            var result = await service.GetAllAsync();

            // Assert
            Assert.NotNull(result);
            Assert.Equal(3, result.Count);
        }

        [Fact]
        public async Task GetByIdAsync_ExistingSalesReturn_ReturnsSalesReturn()
        {
            // Arrange
            var salesReturn = new SalesReturn
            {
                Id = 1,
                ReturnNo = "RET-001",
                CustomerId = 5,
                TotalAmount = 100m,
                Status = "Active"
            };
            _salesReturnRepoMock.Setup(r => r.GetByIdAsync(salesReturn.Id, It.IsAny<CancellationToken>()))
                                .ReturnsAsync(salesReturn);

            var service = CreateService();

            // Act
            var result = await service.GetByIdAsync(salesReturn.Id);

            // Assert
            Assert.NotNull(result);
            Assert.Equal(salesReturn.Id, result.Id);
            Assert.Equal(salesReturn.ReturnNo, result.ReturnNo);
            Assert.Equal(salesReturn.CustomerId, result.CustomerId);
            Assert.Equal(salesReturn.TotalAmount, result.TotalAmount);
            Assert.Equal(salesReturn.Status, result.Status);
        }

        [Fact]
        public async Task GetByIdAsync_NonExistentSalesReturn_ReturnsNull()
        {
            // Arrange
            _salesReturnRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                                .ReturnsAsync((SalesReturn?)null!);

            var service = CreateService();

            // Act
            var result = await service.GetByIdAsync(999);

            // Assert
            Assert.Null(result);
        }

        [Fact]
        public async Task AddAsync_DirectCreateIsRejected()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddAsync(new SalesReturn()));
            _salesReturnRepoMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task UpdateAsync_DirectMutationIsRejected()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.UpdateAsync(new SalesReturn { Id = 1 }));
            _salesReturnRepoMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task DeleteAsync_DirectMutationIsRejected()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.DeleteAsync(1));
            _salesReturnRepoMock.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task GetByIdAsync_ThrowsException_WhenRepositoryThrows()
        {
            // Arrange
            var ex = new InvalidOperationException("DB error");
            _salesReturnRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                                .ThrowsAsync(ex);

            var service = CreateService();

            // Act & Assert
            await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetByIdAsync(1));
        }
    }
}
