using System.Linq;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class ProductCatalogSearchTests
    {
        private static IQueryable<Product> CreateProducts()
        {
            return new[]
            {
                new Product { Id = 1, Sku = "KT-TOY-001", Name = "Number Blocks" },
                new Product { Id = 2, Sku = "KT-BOOK-002", Name = "Learning Burmese" },
                new Product { Id = 3, Sku = "KT-TOY-003", Name = "Color Cards" }
            }.AsQueryable();
        }

        [Theory]
        [InlineData("kt-toy-001", 1)]
        [InlineData("NUMBER", 1)]
        [InlineData("toy", 2)]
        [InlineData("  Burmese  ", 1)]
        public void Apply_FiltersBySkuOrNameCaseInsensitively(string searchText, int expectedCount)
        {
            var result = ProductCatalogSearch.Apply(CreateProducts(), searchText).ToList();

            Assert.Equal(expectedCount, result.Count);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void Apply_EmptySearchReturnsAllProducts(string? searchText)
        {
            var result = ProductCatalogSearch.Apply(CreateProducts(), searchText).ToList();

            Assert.Equal(3, result.Count);
        }

        [Fact]
        public void Apply_NoMatchReturnsNoProducts()
        {
            var result = ProductCatalogSearch.Apply(CreateProducts(), "missing").ToList();

            Assert.Empty(result);
        }

        [Fact]
        public void Apply_ExactBarcodeMatchFindsProductByScannedCode()
        {
            var products = new[]
            {
                new Product { Id = 1, Sku = "KT-TOY-001", Name = "Number Blocks", Barcode = "  9781234567890  " },
                new Product { Id = 2, Sku = "KT-BOOK-002", Name = "Learning Burmese", Barcode = "9789876543210" }
            }.AsQueryable();

            var result = ProductCatalogSearch.Apply(products, "9781234567890").ToList();

            Assert.Equal(1, Assert.Single(result).Id);
        }

        [Fact]
        public void Apply_ExactBarcodeMatchTakesPrecedenceOverNameAndSkuMatches()
        {
            var products = new[]
            {
                new Product { Id = 1, Sku = "KT-TOY-001", Name = "Number Blocks", Barcode = "00612345" },
                new Product { Id = 2, Sku = "00612345-ALT", Name = "00612345 Special Edition", Barcode = "OTHER" }
            }.AsQueryable();

            var result = ProductCatalogSearch.Apply(products, "00612345").ToList();

            Assert.Equal(1, Assert.Single(result).Id);
        }

        [Fact]
        public void Apply_DuplicateExactBarcodesReturnsAllMatchesForDisambiguation()
        {
            var products = new[]
            {
                new Product { Id = 1, Sku = "KT-TOY-001", Name = "Number Blocks", Barcode = "00612345" },
                new Product { Id = 2, Sku = "KT-TOY-002", Name = "Number Cards", Barcode = "00612345" }
            }.AsQueryable();

            var result = ProductCatalogSearch.Apply(products, "00612345").ToList();

            Assert.Equal(new[] { 1, 2 }, result.Select(product => product.Id));
        }
    }
}
