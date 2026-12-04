namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// Line items of a purchase return.
    /// </summary>
    public class PurchaseReturnDetail : EntityBase
    {
        public int PurchaseReturnId { get; set; }
        /// <summary>
        /// Exact source purchase line. Null is retained only for legacy rows that predate
        /// source-line attribution; those rows must resolve to a unique product line.
        /// </summary>
        public int? PurchaseDetailId { get; set; }
        public int ProductId { get; set; }
        public int Quantity { get; set; }
        public int ReceivedQuantity { get; set; }
        public decimal UnitPrice { get; set; }
        public decimal LineTotal { get; set; }
        public string? Notes { get; set; }

        /// <summary>
        /// Navigation property for the product
        /// </summary>
        public Product? Product { get; set; }
    }
}
