using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Represents a product (stock item) in the POS system.
    /// </summary>
    public class Product : EntityBase
    {
        /// <summary>
        /// Primary key.
        /// </summary>
        [Key]
        public new int Id { get; set; }

        /// <summary>
        /// Unique stock keeping unit.
        /// </summary>
        [Required]
        [MaxLength(50)]
        public string Sku { get; set; } = string.Empty;

        /// <summary>
        /// Human‑readable name.
        /// </summary>
        [Required]
        [MaxLength(200)]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Barcode/EAN/UPC for scanning.
        /// </summary>
        [MaxLength(100)]
        public string? Barcode { get; set; }

        /// <summary>
        /// Category this product belongs to (Categories.Id), null when
        /// uncategorised. Used by sale-plan bundle pairing (same-category
        /// best seller) and category reporting.
        /// </summary>
        public int? CategoryId { get; set; }

        /// <summary>
        /// Unit cost price (purchase cost), null when unknown. Used by the
        /// sale-plan margin cap so promo discounts never sell below cost
        /// plus the minimum margin.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal? CostPrice { get; set; }

        /// <summary>
        /// Unit selling price.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal Price { get; set; }

        /// <summary>
        /// Available quantity in stock.
        /// </summary>
        [Range(0, int.MaxValue)]
        public int StockQuantity { get; set; }

        /// <summary>
        /// Minimum stock alert level. When stock falls below this value,
        /// the product is considered low stock and alerts are triggered.
        /// </summary>
        public int? MinStockAlertLevel { get; set; }

        /// <summary>
        /// Reorder point - when stock falls to this level, a purchase order is suggested.
        /// </summary>
        public int? ReorderPoint { get; set; }

        /// <summary>
        /// Maximum stock level for inventory planning.
        /// </summary>
        public int? MaxStockLevel { get; set; }

        /// <summary>
        /// Whether this product requires serial number tracking.
        /// </summary>
        public bool SerialTracked { get; set; } = false;

        /// <summary>
        /// Whether this product requires batch/lot tracking.
        /// </summary>
        public bool BatchTracked { get; set; } = false;

        /// <summary>
        /// Shelf life in days for perishable items. Used for expiry tracking.
        /// </summary>
        public int? ShelfLifeDays { get; set; }

        /// <summary>
        /// Soft delete flag. Products are never permanently deleted;
        /// setting IsActive to false preserves the record for historical sales.
        /// </summary>
        public bool IsActive { get; set; } = true;
    }
}
