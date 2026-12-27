using System;
using System.Collections.Generic;
using System.Linq;

namespace MMNextPOS.Application.Services
{
    public sealed record Tender(string Method, decimal Amount, string? ReferenceNo = null);

    public sealed record SplitPaymentResult(
        bool IsValid, bool IsFullyPaid, decimal AppliedTotal, decimal ChangeAmount,
        decimal RemainingAmount, IReadOnlyDictionary<string, decimal> Breakdown,
        IReadOnlyList<string> Errors);

    public interface ISplitPaymentService
    {
        SplitPaymentResult Evaluate(decimal totalAmount, IReadOnlyList<Tender> tenders, bool allowCredit = false);
    }

    /// <summary>
    /// POS-standard split tender: several payment methods on one bill.
    /// Non-cash tenders (card/QR/bank/mobile) may never exceed the bill —
    /// change is only ever given from cash. A shortfall is credit only when
    /// the shop explicitly allows it; otherwise the bill is not fully paid.
    /// </summary>
    public sealed class SplitPaymentService : ISplitPaymentService
    {
        private static readonly HashSet<string> CashMethods = new(StringComparer.OrdinalIgnoreCase) { "Cash" };
        private static readonly HashSet<string> CreditMethods = new(StringComparer.OrdinalIgnoreCase) { "Credit" };

        public SplitPaymentResult Evaluate(decimal totalAmount, IReadOnlyList<Tender> tenders, bool allowCredit = false)
        {
            var errors = new List<string>();
            if (totalAmount < 0) errors.Add("Total amount cannot be negative.");
            tenders ??= Array.Empty<Tender>();

            var breakdown = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            decimal cash = 0m, nonCash = 0m;
            foreach (var t in tenders)
            {
                if (string.IsNullOrWhiteSpace(t.Method)) { errors.Add("Payment method is required."); continue; }
                if (t.Amount <= 0) { errors.Add($"Tender amount for {t.Method} must be positive."); continue; }
                var method = t.Method.Trim();
                breakdown[method] = breakdown.GetValueOrDefault(method) + t.Amount;
                if (CashMethods.Contains(method)) cash += t.Amount;
                else if (!CreditMethods.Contains(method)) nonCash += t.Amount;
            }

            if (nonCash > totalAmount)
                errors.Add("Non-cash payment exceeds the bill total; change can only be given from cash.");

            var dueAfterNonCash = Math.Max(0m, totalAmount - nonCash);
            var change = Math.Max(0m, cash - dueAfterNonCash);
            var applied = nonCash + Math.Min(cash, dueAfterNonCash);
            var remaining = Math.Max(0m, totalAmount - applied);
            var fullyPaid = errors.Count == 0 && remaining == 0m;
            if (remaining > 0 && !allowCredit && errors.Count == 0)
                errors.Add("Payment is short; enable credit to leave a balance outstanding.");

            return new SplitPaymentResult(
                errors.Count == 0, fullyPaid,
                Math.Round(applied, 2, MidpointRounding.ToEven),
                Math.Round(change, 2, MidpointRounding.ToEven),
                Math.Round(remaining, 2, MidpointRounding.ToEven),
                breakdown, errors);
        }
    }
}
