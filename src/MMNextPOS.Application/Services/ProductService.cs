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

        public Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
        {
            return _productRepo.AddAsync(product, cancellationToken);
        }

        public Task UpdateAsync(Product product, CancellationToken cancellationToken = default)
        {
            return _productRepo.UpdateAsync(product, cancellationToken);
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            return _productRepo.DeleteAsync(id, cancellationToken);
        }

        public async Task<IReadOnlyList<Product>> SearchAsync(string keyword, int skip, int take, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                // Empty keyword falls back to all active, non-deleted products
                return await _productRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            }
            return await _productRepo.SearchAsync(keyword, skip, take, cancellationToken).ConfigureAwait(false);
        }

        public Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(barcode))
                return Task.FromResult<Product?>(null);
            return _productRepo.GetByBarcodeAsync(barcode, cancellationToken);
        }
    }
}
