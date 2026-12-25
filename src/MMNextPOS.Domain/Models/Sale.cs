using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Represents a sales transaction (header) with customer info for display.
    /// </summary>
    public class Sale : EntityBase
    {
        [Key]
        public new int Id { get; set; }

        [Required]
        public int CustomerId { get; set; }

        // Not mapped to DB column; populated via JOIN or lookup for display
        [NotMapped]
        public string? CustomerName { get; set; }

        /// <summary>Customer phone for display/search on the sales list. Not mapped.</summary>
        [NotMapped]
        public string? CustomerPhone { get; set; }

        /// <summary>Cashier (CreatedBy user) display name for the sales list. Not mapped.</summary>
        [NotMapped]
        public string? CashierName { get; set; }

        /// <summary>Total item quantity across all lines, for the sales list. Not mapped.</summary>
        [NotMapped]
        public int ItemCount { get; set; }

        public DateTime SaleDate { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gross value of all lines before discounts and taxes
        /// (sum of quantity × unit price).
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal SubTotal { get; set; }

        /// <summary>
        /// Total discount applied to the sale: line discounts plus any header discount.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal DiscountAmount { get; set; }

        /// <summary>
        /// Total tax applied to the sale: line taxes plus any header tax.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal TaxAmount { get; set; }

        /// <summary>
        /// Amount payable after discounts and taxes (SubTotal − DiscountAmount + TaxAmount).
        /// Always equal to <see cref="TotalAmount"/>, which is retained for backward
        /// compatibility with existing queries and reports.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal NetAmount { get; set; }

        /// <summary>
        /// Amount tendered/applied by the customer at the point of sale.
        /// Zero means a credit sale with the full net amount left outstanding.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal PaidAmount { get; set; }

        /// <summary>
        /// Change returned to the customer when the tendered amount exceeds the net amount.
        /// </summary>
        [Range(0, double.MaxValue)]
        public decimal ChangeAmount { get; set; }

        /// <summary>
        /// Payment method for the amount tendered: Cash, Card, Bank Transfer, QR, Credit.
        /// </summary>
        [MaxLength(50)]
        public string? PaymentMethod { get; set; }

        [Range(0, double.MaxValue)]
        public decimal TotalAmount { get; set; }

        /// <summary>
        /// Sale status (e.g., "Completed", "Hold", "Voided", "Draft")
        /// </summary>
        [MaxLength(50)]
        public string? Status { get; set; }

        /// <summary>
        /// Optional location/branch identifier for multi-location support
        /// </summary>
        public int? LocationId { get; set; }

        /// <summary>
        /// Auto-generated invoice number (e.g., "INV-2026-000042")
        /// </summary>
        [MaxLength(50)]
        public string? InvoiceNo { get; set; }

        /// <summary>
        /// Till/terminal that rang up the sale (machine name + device
        /// fingerprint prefix) for multi-terminal X/Z reporting.
        /// Null on legacy sales recorded before terminal stamping.
        /// </summary>
        [MaxLength(64)]
        public string? TerminalId { get; set; }

        /// <summary>
        /// Open cash shift the sale was rung into, when the cashier had a
        /// shift open. Cash tenders increment that shift's drawer totals.
        /// </summary>
        public int? CashShiftId { get; set; }

        /// <summary>Loyalty points earned by this sale (ledger in LoyaltyTransactions).</summary>
        public int LoyaltyPointsEarned { get; set; }

        /// <summary>Loyalty points redeemed against this sale (value applied as discount).</summary>
        public int LoyaltyPointsRedeemed { get; set; }

        /// <summary>
        /// Navigation property for sale line items
        /// </summary>
        public ICollection<SaleDetail> SaleDetails { get; set; } = new List<SaleDetail>();
    }
}
