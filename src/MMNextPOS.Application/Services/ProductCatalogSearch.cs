using System;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Applies the product catalog's in-memory search semantics.
    /// </summary>
    public static class ProductCatalogSearch
    {
        public static IQueryable<Product> Apply(IQueryable<Product> products, string? searchText)
        {
            ArgumentNullException.ThrowIfNull(products);

            if (string.IsNullOrWhiteSpace(searchText))
            {
                return products;
            }

            var term = searchText.Trim();
            var catalog = products.ToList();
            var barcodeMatches = catalog
                .Where(product => string.Equals(product.Barcode?.Trim(), term, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (barcodeMatches.Count > 0)
            {
                return barcodeMatches.AsQueryable();
            }

            return catalog.Where(product =>
                product.Sku.Contains(term, StringComparison.OrdinalIgnoreCase)
                || product.Name.Contains(term, StringComparison.OrdinalIgnoreCase)).AsQueryable();
        }
    }
}
