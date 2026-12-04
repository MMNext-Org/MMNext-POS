using System;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class ProductCatalogRulesTests
    {
        [Fact]
        public void NormalizeAndValidate_TrimsCatalogTextAndConvertsBlankBarcodeToNull()
        {
            var product = new Product
            {
                Sku = "  KT-TOY-001  ",
                Name = "  Number Blocks  ",
                Barcode = "   ",
                Price = 1500m
            };

            var normalized = ProductCatalogRules.NormalizeAndValidate(product);

            Assert.Same(product, normalized);
            Assert.Equal("KT-TOY-001", normalized.Sku);
            Assert.Equal("Number Blocks", normalized.Name);
            Assert.Null(normalized.Barcode);
        }

        [Theory]
        [InlineData(" ", "Blocks", null, 1, "SKU is required.")]
        [InlineData("SKU", " ", null, 1, "Product name is required.")]
        [InlineData("SKU", "Blocks", null, -1, "Price cannot be negative.")]
        public void NormalizeAndValidate_InvalidRequiredFieldsOrPrice_ThrowsValidationException(
            string sku,
            string name,
            string? barcode,
            int price,
            string expectedMessage)
        {
            var product = new Product { Sku = sku, Name = name, Barcode = barcode, Price = price };

            var exception = Assert.Throws<ValidationException>(
                () => ProductCatalogRules.NormalizeAndValidate(product));

            Assert.Equal(expectedMessage, exception.Message);
        }

        [Fact]
        public void GetValidationError_AcceptsMaximumStoredPriceAtCurrencyPrecision()
        {
            var product = new Product { Sku = "SKU", Name = "Blocks", Price = 9999999999999999.99m };

            Assert.Null(ProductCatalogRules.GetValidationError(product));
        }

        [Fact]
        public void GetValidationError_RejectsPriceBeyondDecimalColumnRange()
        {
            var product = new Product { Sku = "SKU", Name = "Blocks", Price = 10000000000000000m };

            Assert.Equal(
                "Price exceeds the maximum supported value of 9999999999999999.99.",
                ProductCatalogRules.GetValidationError(product));
        }

        [Fact]
        public void GetValidationError_RejectsPriceWithMoreThanTwoFractionalDigits()
        {
            var product = new Product { Sku = "SKU", Name = "Blocks", Price = 12.345m };

            Assert.Equal(
                "Price cannot have more than two decimal places.",
                ProductCatalogRules.GetValidationError(product));
        }

        [Fact]
        public void NormalizeAndValidate_EnforcesDomainFieldLengths()
        {
            var oversizedSku = new Product { Sku = new string('S', 51), Name = "Blocks" };
            var oversizedName = new Product { Sku = "SKU", Name = new string('N', 201) };
            var oversizedBarcode = new Product { Sku = "SKU", Name = "Blocks", Barcode = new string('B', 101) };

            Assert.Equal("SKU cannot exceed 50 characters.", ProductCatalogRules.GetValidationError(oversizedSku));
            Assert.Equal("Product name cannot exceed 200 characters.", ProductCatalogRules.GetValidationError(oversizedName));
            Assert.Equal("Barcode cannot exceed 100 characters.", ProductCatalogRules.GetValidationError(oversizedBarcode));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void ApplyEditableFields_ChangesCatalogFieldsWithoutChangingStockOrInventoryMetadata(bool isActive)
        {
            var product = new Product
            {
                Id = 42,
                Sku = "OLD-SKU",
                Name = "Old name",
                Barcode = "111",
                Price = 100m,
                StockQuantity = 17,
                MinStockAlertLevel = 3,
                ReorderPoint = 5,
                MaxStockLevel = 40,
                SerialTracked = true,
                BatchTracked = true,
                ShelfLifeDays = 365,
                IsActive = !isActive
            };

            ProductCatalogRules.ApplyEditableFields(product, " NEW-SKU ", " New name ", " 222 ", 125m, isActive);

            Assert.Equal("NEW-SKU", product.Sku);
            Assert.Equal("New name", product.Name);
            Assert.Equal("222", product.Barcode);
            Assert.Equal(125m, product.Price);
            Assert.Equal(isActive, product.IsActive);
            Assert.Equal(17, product.StockQuantity);
            Assert.Equal(3, product.MinStockAlertLevel);
            Assert.Equal(5, product.ReorderPoint);
            Assert.Equal(40, product.MaxStockLevel);
            Assert.True(product.SerialTracked);
            Assert.True(product.BatchTracked);
            Assert.Equal(365, product.ShelfLifeDays);
        }

        [Fact]
        public void ApplyEditableFields_InvalidEdit_DoesNotPartiallyChangeTarget()
        {
            var product = new Product { Sku = "OLD-SKU", Name = "Old name", Price = 100m, StockQuantity = 17 };

            Assert.Throws<ValidationException>(() =>
                ProductCatalogRules.ApplyEditableFields(product, "NEW-SKU", " ", null, 200m, false));

            Assert.Equal("OLD-SKU", product.Sku);
            Assert.Equal("Old name", product.Name);
            Assert.Equal(100m, product.Price);
            Assert.Equal(17, product.StockQuantity);
            Assert.True(product.IsActive);
        }
    }
}
