namespace MMNextPOS.Domain.Models
{
    /// <summary>Physical stock count session (stocktake) with variance approval.</summary>
    public class Stocktake : EntityBase
    {
        public int? LocationId { get; set; }
        public DateTime StartedAt { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAt { get; set; }
        public string Status { get; set; } = "Counting"; // Counting | PendingApproval | Completed | Cancelled
        public bool BlindCount { get; set; } = true;
        public decimal TotalVarianceValue { get; set; }
        public int? ApprovedByUserId { get; set; }
    }

    public class StocktakeLine : EntityBase
    {
        public int StocktakeId { get; set; }
        public int ProductId { get; set; }
        public int ExpectedQuantity { get; set; }
        public int? CountedQuantity { get; set; }
        public decimal UnitCost { get; set; }
        public int VarianceQuantity => (CountedQuantity ?? ExpectedQuantity) - ExpectedQuantity;
        public decimal VarianceValue => VarianceQuantity * UnitCost;
    }
}
