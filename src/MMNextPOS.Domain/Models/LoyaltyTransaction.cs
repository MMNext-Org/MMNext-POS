namespace MMNextPOS.Domain.Models
{
    /// <summary>Append-only loyalty points ledger (earn/redeem/expire/adjust).</summary>
    public class LoyaltyTransaction : EntityBase
    {
        public int CustomerId { get; set; }
        public int? SaleId { get; set; }
        public string TransactionType { get; set; } = "Earn"; // Earn | Redeem | Expire | Adjust
        public int Points { get; set; } // signed: earn +, redeem -
        public int BalanceAfter { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public string? Notes { get; set; }
    }
}
