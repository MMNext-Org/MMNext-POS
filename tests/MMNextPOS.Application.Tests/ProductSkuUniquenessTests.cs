using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class ProductSkuUniquenessTests
    {
        private readonly Mock<IProductRepository> _productRepository = new();

        private ProductService CreateService()
        {
            return new ProductService(_productRepository.Object);
        }

        [Fact]
        public async Task AddAsync_RejectsSkuUsedByAnotherProduct()
        {
            var product = new Product { Sku = " SKU-001 ", Name = "Blocks", Price = 100m };
            _productRepository
                .Setup(repository => repository.ExistsBySkuAsync("SKU-001", null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateService().AddAsync(product));

            Assert.Equal("A product with this SKU already exists.", exception.Message);
            _productRepository.Verify(
                repository => repository.AddAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_RejectsChangingToAnotherProductsSku()
        {
            var product = new Product { Id = 12, Sku = "SKU-002", Name = "Blocks", Price = 100m };
            _productRepository
                .Setup(repository => repository.ExistsBySkuAsync("SKU-002", 12, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var exception = await Assert.ThrowsAsync<ValidationException>(() => CreateService().UpdateAsync(product));

            Assert.Equal("A product with this SKU already exists.", exception.Message);
            _productRepository.Verify(
                repository => repository.UpdateAsync(It.IsAny<Product>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task UpdateAsync_AllowsProductToRetainItsOwnSku()
        {
            var product = new Product { Id = 12, Sku = "SKU-001", Name = "Updated Blocks", Price = 110m };
            _productRepository
                .Setup(repository => repository.ExistsBySkuAsync("SKU-001", 12, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            await CreateService().UpdateAsync(product);

            _productRepository.Verify(
                repository => repository.ExistsBySkuAsync("SKU-001", 12, It.IsAny<CancellationToken>()),
                Times.Once);
            _productRepository.Verify(
                repository => repository.UpdateAsync(product, It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
