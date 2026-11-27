using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public interface IProductService
    {
        Task<Product?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default);
        Task UpdateAsync(Product product, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>
        /// Search products by keyword across Sku, Name, and Barcode.
        /// <paramref name="searchMethod"/> is "Contains" (default) or "StartsWith" and
        /// controls whether the keyword matches anywhere or only at the start.
        /// </summary>
        Task<IReadOnlyList<Product>> SearchAsync(string keyword, int skip, int take, string searchMethod = "Contains", CancellationToken cancellationToken = default);

        /// <summary>
        /// Get a single product by exact barcode match.
        /// Returns null if no active, non-deleted product has the given barcode.
        /// </summary>
        Task<Product?> GetByBarcodeAsync(string barcode, CancellationToken cancellationToken = default);
    }
}
