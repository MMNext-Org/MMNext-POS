using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public sealed record ShiftReport(
        string ReportType, decimal OpeningFloat, decimal CashSales, decimal CashRefunds,
        decimal CashIn, decimal CashOut, decimal ExpectedCash, decimal? CountedCash,
        decimal? Variance, string VarianceStatus, bool ClosesShift);

    public interface ICashShiftService
    {
        decimal DenominationTotal(IReadOnlyDictionary<decimal, int> counts);
        decimal ExpectedCash(decimal openingFloat, decimal cashSales, decimal cashRefunds, decimal cashIn, decimal cashOut);
        ShiftReport BuildReport(CashShift shift, string reportType, decimal? countedCash = null, decimal tolerance = 0m);
        IReadOnlyList<string> ValidateMovement(CashMovement movement);
    }

    /// <summary>
    /// Cash management to POS standard: shift float, cash in/out with reason,
    /// denomination counting, X-report (mid-shift read, does not close) and
    /// Z-report (close + variance). Expected cash is always derived, never typed.
    /// </summary>
    public sealed class CashShiftService : ICashShiftService
    {
        /// <summary>Myanmar kyat note denominations commonly counted in a drawer.</summary>
        public static readonly decimal[] MyanmarDenominations =
            { 20000m, 10000m, 5000m, 1000m, 500m, 200m, 100m, 50m };

        public decimal DenominationTotal(IReadOnlyDictionary<decimal, int> counts)
        {
            if (counts == null) throw new ArgumentNullException(nameof(counts));
            decimal total = 0m;
            foreach (var (denomination, count) in counts)
            {
                if (denomination <= 0) throw new ArgumentException("Denomination must be positive.", nameof(counts));
                if (count < 0) throw new ArgumentException("Note count cannot be negative.", nameof(counts));
                total += denomination * count;
            }
            return total;
        }

        public decimal ExpectedCash(decimal openingFloat, decimal cashSales, decimal cashRefunds, decimal cashIn, decimal cashOut)
            => Math.Round(openingFloat + cashSales - cashRefunds + cashIn - cashOut, 2, MidpointRounding.ToEven);

        public ShiftReport BuildReport(CashShift shift, string reportType, decimal? countedCash = null, decimal tolerance = 0m)
        {
            if (shift == null) throw new ArgumentNullException(nameof(shift));
            var type = (reportType ?? string.Empty).Trim().ToUpperInvariant();
            if (type != "X" && type != "Z")
                throw new ArgumentException("Report type must be X (read) or Z (close).", nameof(reportType));
            if (type == "Z" && countedCash == null)
                throw new ArgumentException("A Z-report requires the counted cash (denomination count).", nameof(countedCash));
            if (shift.Status == "Closed" && type == "Z")
                throw new InvalidOperationException("Shift is already closed; a second Z-report would double-count the drawer.");

            var expected = ExpectedCash(shift.OpeningFloat, shift.CashSales, shift.CashRefunds, shift.CashIn, shift.CashOut);
            decimal? variance = countedCash.HasValue ? countedCash.Value - expected : null;
            var status = !variance.HasValue ? "NotCounted"
                : Math.Abs(variance.Value) <= tolerance ? "Balanced"
                : variance.Value > 0 ? "Over" : "Short";

            if (type == "Z")
            {
                shift.ExpectedCash = expected;
                shift.CountedCash = countedCash;
                shift.Variance = variance;
                shift.Status = "Closed";
                shift.ClosedAt = DateTime.UtcNow;
            }
            return new ShiftReport(type, shift.OpeningFloat, shift.CashSales, shift.CashRefunds,
                shift.CashIn, shift.CashOut, expected, countedCash, variance, status, type == "Z");
        }

        public IReadOnlyList<string> ValidateMovement(CashMovement movement)
        {
            var errors = new List<string>();
            if (movement == null) { errors.Add("Cash movement is required."); return errors; }
            var type = (movement.MovementType ?? string.Empty).Trim();
            if (!new[] { "CashIn", "CashOut", "Payout", "SafeDrop" }.Contains(type, StringComparer.OrdinalIgnoreCase))
                errors.Add("Movement type must be CashIn, CashOut, Payout or SafeDrop.");
            if (movement.Amount <= 0) errors.Add("Amount must be positive.");
            if (!type.Equals("CashIn", StringComparison.OrdinalIgnoreCase) && string.IsNullOrWhiteSpace(movement.Reason))
                errors.Add("A reason is required when cash leaves the drawer.");
            return errors;
        }
    }
}
