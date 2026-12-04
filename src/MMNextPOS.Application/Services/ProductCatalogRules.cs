using System;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Validates and maps the fields maintained by the product catalog editor.
    /// Inventory quantities and tracking metadata remain owned by inventory workflows.
    /// </summary>
    public static class ProductCatalogRules
    {
        private const decimal MaximumStoredPrice = 9999999999999999.99m;

        public static string? GetValidationError(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            var sku = product.Sku?.Trim();
            if (string.IsNullOrWhiteSpace(sku))
                return "SKU is required.";
            if (sku.Length > 50)
                return "SKU cannot exceed 50 characters.";

            var name = product.Name?.Trim();
            if (string.IsNullOrWhiteSpace(name))
                return "Product name is required.";
            if (name.Length > 200)
                return "Product name cannot exceed 200 characters.";

            var barcode = product.Barcode?.Trim();
            if (barcode?.Length > 100)
                return "Barcode cannot exceed 100 characters.";

            if (product.Price < 0m)
                return "Price cannot be negative.";
            if (decimal.Round(product.Price, 2, MidpointRounding.AwayFromZero) != product.Price)
                return "Price cannot have more than two decimal places.";
            if (product.Price > MaximumStoredPrice)
                return "Price exceeds the maximum supported value of 9999999999999999.99.";

            return null;
        }

        public static Product NormalizeAndValidate(Product product)
        {
            ArgumentNullException.ThrowIfNull(product);

            product.Sku = product.Sku?.Trim() ?? string.Empty;
            product.Name = product.Name?.Trim() ?? string.Empty;
            product.Barcode = string.IsNullOrWhiteSpace(product.Barcode) ? null : product.Barcode.Trim();

            var validationError = GetValidationError(product);
            if (validationError != null)
                throw new ValidationException(validationError);

            return product;
        }

        public static void ApplyEditableFields(
            Product target,
            string? sku,
            string? name,
            string? barcode,
            decimal price,
            bool isActive)
        {
            ArgumentNullException.ThrowIfNull(target);

            var editedFields = NormalizeAndValidate(new Product
            {
                Sku = sku ?? string.Empty,
                Name = name ?? string.Empty,
                Barcode = barcode,
                Price = price,
                IsActive = isActive
            });

            target.Sku = editedFields.Sku;
            target.Name = editedFields.Name;
            target.Barcode = editedFields.Barcode;
            target.Price = editedFields.Price;
            target.IsActive = editedFields.IsActive;
        }
    }
}
