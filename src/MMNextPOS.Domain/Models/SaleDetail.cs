using System;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Represents a line item of a sale.
    /// </summary>
    public class SaleDetail : ITenantEntity
    {
        [Key]
        public int Id { get; set; }

        public int TenantId { get; set; } = TenantConstants.DefaultTenantId;

        [Required]
        public int SaleId { get; set; }

        [Required]
        public int ProductId { get; set; }

        [Range(1, int.MaxValue)]
        public int Quantity { get; set; }

        [Range(0, double.MaxValue)]
        public decimal UnitPrice { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal TaxAmount { get; set; }
        public decimal LineTotal { get; set; }
        public decimal DiscountPercentage { get; set; }
        public bool IsDeleted { get; set; }

        /// <summary>
        /// Navigation property for the product
        /// </summary>
        public Product? Product { get; set; }

        /// <summary>
        /// Calculates the line total: Quantity * UnitPrice - DiscountAmount + TaxAmount
        /// </summary>
        public decimal CalculateLineTotal()
        {
            return Quantity * UnitPrice - DiscountAmount + TaxAmount;
        }
    }
}
