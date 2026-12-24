using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>One row of the payment-method breakdown report.</summary>
    public sealed record PaymentBreakdownRow(
        string Method, int PaymentCount, int SaleCount, decimal TotalAmount, decimal SharePercent);

    /// <summary>One row of the per-terminal takings report.</summary>
    public sealed record TerminalTakingsRow(
        string TerminalId, int SaleCount, decimal SalesTotal, decimal PaidTotal);

    public interface IPaymentBreakdownService
    {
        IReadOnlyList<PaymentBreakdownRow> ByMethod(IEnumerable<Payment> payments);
        IReadOnlyList<TerminalTakingsRow> ByTerminal(IEnumerable<Sale> sales);
    }

    /// <summary>
    /// Payment-method breakdown + per-terminal takings (POS-standard reports).
    /// Split tenders persist as one Payments row per tender, so grouping the
    /// payment rows by method gives the true tender mix; voided sales are
    /// excluded from terminal takings. Pure aggregation — the caller loads
    /// the date range, this only sums, so it is unit-testable without a DB.
    /// </summary>
    public sealed class PaymentBreakdownService : IPaymentBreakdownService
    {
        public IReadOnlyList<PaymentBreakdownRow> ByMethod(IEnumerable<Payment> payments)
        {
            var rows = (payments ?? Enumerable.Empty<Payment>())
                .Where(p => p != null && !p.IsDeleted
                    && !string.Equals(p.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(p.Status, "Bounced", StringComparison.OrdinalIgnoreCase))
                .GroupBy(p => NormalizeMethod(p.Method), StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    Method = g.Key,
                    PaymentCount = g.Count(),
                    SaleCount = g.Where(p => p.SaleId.HasValue).Select(p => p.SaleId!.Value).Distinct().Count(),
                    Total = Math.Round(g.Sum(p => p.Amount), 2, MidpointRounding.ToEven)
                })
                .OrderByDescending(r => r.Total)
                .ToList();

            var grandTotal = rows.Sum(r => r.Total);
            return rows.Select(r => new PaymentBreakdownRow(
                r.Method, r.PaymentCount, r.SaleCount, r.Total,
                grandTotal > 0m
                    ? Math.Round(r.Total / grandTotal * 100m, 1, MidpointRounding.ToEven)
                    : 0m)).ToList();
        }

        public IReadOnlyList<TerminalTakingsRow> ByTerminal(IEnumerable<Sale> sales)
        {
            return (sales ?? Enumerable.Empty<Sale>())
                .Where(s => s != null && !s.IsDeleted
                    && !string.Equals(s.Status, "Voided", StringComparison.OrdinalIgnoreCase))
                .GroupBy(s => string.IsNullOrWhiteSpace(s.TerminalId) ? "(no terminal)" : s.TerminalId.Trim(),
                    StringComparer.OrdinalIgnoreCase)
                .Select(g => new TerminalTakingsRow(
                    g.Key,
                    g.Count(),
                    Math.Round(g.Sum(s => s.NetAmount), 2, MidpointRounding.ToEven),
                    Math.Round(g.Sum(s => s.PaidAmount), 2, MidpointRounding.ToEven)))
                .OrderByDescending(r => r.SalesTotal)
                .ToList();
        }

        private static string NormalizeMethod(string? method)
            => string.IsNullOrWhiteSpace(method) ? "Cash" : method.Trim();
    }

    /// <summary>
    /// Builds the stable terminal id stamped on every sale: readable machine
    /// name plus a short device-fingerprint suffix, so two tills with the
    /// same PC name still report separately. Capped at the 64-char column.
    /// </summary>
    public static class TerminalIdFactory
    {
        public static string FromMachine(string? machineName, string? fingerprintHash)
        {
            var name = Sanitize(machineName);
            if (name.Length == 0) name = "TILL";
            var suffix = Sanitize(fingerprintHash).ToUpperInvariant();
            if (suffix.Length > 8) suffix = suffix.Substring(0, 8);
            var id = suffix.Length > 0 ? $"{name}-{suffix}" : name;
            return id.Length > 64 ? id.Substring(0, 64) : id;
        }

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return string.Empty;
            var chars = value.Trim()
                .Select(c => char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '-')
                .ToArray();
            return new string(chars).Trim('-');
        }
    }
}
