namespace MMNextPOS.Domain.Models
{
    /// <summary>One cashier drawer session (POS standard: shift open/close + Z-report).</summary>
    public class CashShift : EntityBase
    {
        public int UserId { get; set; }
        public int? LocationId { get; set; }
        public DateTime OpenedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ClosedAt { get; set; }
        public decimal OpeningFloat { get; set; }
        public decimal CashSales { get; set; }
        public decimal CashRefunds { get; set; }
        public decimal CashIn { get; set; }
        public decimal CashOut { get; set; }
        public decimal ExpectedCash { get; set; }
        public decimal? CountedCash { get; set; }
        public decimal? Variance { get; set; }
        public string Status { get; set; } = "Open"; // Open | Closed
        public string? CloseNotes { get; set; }
    }

    /// <summary>Cash in/out, payout or safe-drop during a shift. Reason is required for money leaving the drawer.</summary>
    public class CashMovement : EntityBase
    {
        public int CashShiftId { get; set; }
        public string MovementType { get; set; } = "CashIn"; // CashIn | CashOut | Payout | SafeDrop
        public decimal Amount { get; set; }
        public string? Reason { get; set; }
        public int? ApprovedByUserId { get; set; }
    }
}
