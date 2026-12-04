using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class ProductService : IProductService
    {
        private readonly IProductRepository _productRepo;

        public ProductService(IProductRepository productRepo)
        {
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
        }

        public Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _productRepo.GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _productRepo.GetAllAsync(cancellationToken);
        }

        public Task<IReadOnlyList<Product>> GetLowStockProductsAsync(CancellationToken cancellationToken = default)
        {
            return _productRepo.GetLowStockProductsAsync(cancellationToken);
        }

        public async Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
        {
            ProductCatalogRules.NormalizeAndValidate(product);
            if (await _productRepo.ExistsBySkuAsync(product.Sku, cancellationToken: cancellationToken).ConfigureAwait(false))
                throw new ValidationException("A product with this SKU already exists.");

            return await _productRepo.AddAsync(product, cancellationToken).ConfigureAwait(false);
        }

        public async Task UpdateAsync(Product product, CancellationToken cancellationToken = default)
        {
            ProductCatalogRules.NormalizeAndValidate(product);
            if (await _productRepo.ExistsBySkuAsync(product.Sku, product.Id, cancellationToken).ConfigureAwait(false))
                throw new ValidationException("A product with this SKU already exists.");

            await _productRepo.UpdateAsync(product, cancellationToken).ConfigureAwait(false);
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            return _productRepo.DeleteAsync(id, cancellationToken);
        }
    }
}
