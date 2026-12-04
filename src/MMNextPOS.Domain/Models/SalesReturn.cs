using System;

namespace MMNextPOS.Domain.Models
{
    /// <summary>
    /// A reconciled sales return transaction. Return records are append-only ledger history.
    /// </summary>
    public class SalesReturn : EntityBase
    {
        public string ReturnNo { get; set; } = string.Empty;
        public string? RequestKey { get; set; }
        public string? RequestHash { get; set; }
        public int SaleId { get; set; }
        public int? CustomerId { get; set; }
        public DateTime ReturnDate { get; set; }
        public decimal TotalAmount { get; set; }
        public string? Reason { get; set; }
        public string Status { get; set; } = "Completed";
        public int? CreatedByUserId { get; set; }
    }
}
