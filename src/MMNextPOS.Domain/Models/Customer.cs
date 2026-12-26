using System;
using System.ComponentModel.DataAnnotations;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Represents a customer of the POS system.
    /// </summary>
    public class Customer : EntityBase
    {
        [Key]
        public new int Id { get; set; }

        [Required]
        [MaxLength(20)]
        public string Code { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string Name { get; set; } = string.Empty;

        [MaxLength(200)]
        public string? Address { get; set; }

        [MaxLength(20)]
        public string? Phone { get; set; }

        [MaxLength(100)]
        public string? Email { get; set; }

        /// <summary>
        /// Customer type for tax jurisdiction: Retail, Wholesale, TaxExempt, Government, Export
        /// </summary>
        [MaxLength(20)]
        public string? CustomerType { get; set; }

        public bool IsActive { get; set; } = true;

        /// <summary>Loyalty points balance (ledger in LoyaltyTransactions).</summary>
        public int LoyaltyPoints { get; set; }

        /// <summary>Credit limit for debt sales; null/0 = no credit allowed.</summary>
        public decimal? CreditLimit { get; set; }
    }
}
