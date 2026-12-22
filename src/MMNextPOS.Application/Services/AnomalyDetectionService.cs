using System;
using System.Collections.Generic;
using System.Linq;

namespace MMNextPOS.Application.Services
{
    public sealed record AnomalySaleInput(
        int SaleId,
        string? InvoiceNo,
        int? UserId,
        DateTime SaleDate,
        decimal SubTotal,
        decimal DiscountAmount,
        decimal NetAmount,
        string? Status);

    public sealed record AnomalyReturnInput(
        int ReturnId,
        int SaleId,
        int? UserId,
        DateTime ReturnDate,
        decimal TotalAmount);

    public enum AnomalySeverity
    {
        Low,
        Medium,
        High
    }

    public sealed record AnomalyFlag(
        string Rule,
        AnomalySeverity Severity,
        int? UserId,
        int? SaleId,
        int? ReturnId,
        DateTime OccurredAt,
        string Description);

    public sealed record AnomalyOptions(
        decimal MaxDiscountRate = 0.30m,
        int MaxReturnsPerUserPerDay = 5,
        decimal MaxReturnRatePerUser = 0.20m,
        int MinSalesForReturnRate = 10,
        int MaxCancelledPerUserPerDay = 3,
        int BusinessHourStart = 6,
        int BusinessHourEnd = 23);

    public interface IAnomalyDetectionService
    {
        IReadOnlyList<AnomalyFlag> Detect(
            IEnumerable<AnomalySaleInput> sales,
            IEnumerable<AnomalyReturnInput> returns,
            AnomalyOptions? options = null);
    }

    /// <summary>
    /// Rule-based anomaly/fraud detection over sales and returns.
    /// Deterministic and offline; thresholds are configurable via
    /// AnomalyOptions. Rules:
    /// - HighDiscountRate: discount above the allowed share of subtotal.
    /// - ReturnExceedsSale: refund larger than the original sale net
    ///   (should be impossible after the return-logic fix; flag if seen).
    /// - ExcessiveReturns: a user processing many returns in one day, or
    ///   a return rate far above normal for their sales volume.
    /// - CancelledSaleSpike: many cancelled/voided sales by one user/day.
    /// - DuplicateInvoiceNo: same invoice number on multiple sales.
    /// - AfterHoursSale: sale outside business hours (low severity).
    /// IAiProvider may later explain flags in Burmese; it never invents them.
    /// </summary>
    public sealed class AnomalyDetectionService : IAnomalyDetectionService
    {
        private static readonly string[] CancelledStatuses = { "Cancelled", "Canceled", "Voided", "Void" };

        public IReadOnlyList<AnomalyFlag> Detect(
            IEnumerable<AnomalySaleInput> sales,
            IEnumerable<AnomalyReturnInput> returns,
            AnomalyOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(sales);
            ArgumentNullException.ThrowIfNull(returns);
            var opt = options ?? new AnomalyOptions();
            var saleList = sales.ToList();
            var returnList = returns.ToList();
            var flags = new List<AnomalyFlag>();

            foreach (var sale in saleList)
            {
                if (sale.SubTotal > 0 && sale.DiscountAmount > 0)
                {
                    var rate = sale.DiscountAmount / sale.SubTotal;
                    if (rate > opt.MaxDiscountRate)
                    {
                        flags.Add(new AnomalyFlag(
                            "HighDiscountRate", AnomalySeverity.Medium, sale.UserId, sale.SaleId, null,
                            sale.SaleDate,
                            $"Sale {sale.InvoiceNo ?? sale.SaleId.ToString()} discount {rate:P0} of subtotal exceeds {opt.MaxDiscountRate:P0} limit."));
                    }
                }

                var hour = sale.SaleDate.Hour;
                if (hour < opt.BusinessHourStart || hour >= opt.BusinessHourEnd)
                {
                    flags.Add(new AnomalyFlag(
                        "AfterHoursSale", AnomalySeverity.Low, sale.UserId, sale.SaleId, null,
                        sale.SaleDate,
                        $"Sale {sale.InvoiceNo ?? sale.SaleId.ToString()} recorded at {sale.SaleDate:HH:mm}, outside business hours."));
                }
            }

            var salesById = saleList
                .GroupBy(s => s.SaleId)
                .ToDictionary(g => g.Key, g => g.First());
            // Cumulative per sale: splitting one oversized refund into
            // several returns must not slip past the check.
            var returnedBySale = returnList
                .GroupBy(r => r.SaleId)
                .ToDictionary(g => g.Key, g => g.Sum(r => r.TotalAmount));
            foreach (var ret in returnList)
            {
                if (salesById.TryGetValue(ret.SaleId, out var original)
                    && returnedBySale[ret.SaleId] > original.NetAmount)
                {
                    flags.Add(new AnomalyFlag(
                        "ReturnExceedsSale", AnomalySeverity.High, ret.UserId, ret.SaleId, ret.ReturnId,
                        ret.ReturnDate,
                        $"Return {ret.ReturnId} refund {ret.TotalAmount:N0} exceeds original sale net {original.NetAmount:N0}."));
                }
            }

            foreach (var group in returnList
                         .Where(r => r.UserId.HasValue)
                         .GroupBy(r => (r.UserId!.Value, r.ReturnDate.Date)))
            {
                if (group.Count() > opt.MaxReturnsPerUserPerDay)
                {
                    flags.Add(new AnomalyFlag(
                        "ExcessiveReturns", AnomalySeverity.Medium, group.Key.Value, null, null,
                        group.Key.Date,
                        $"User {group.Key.Value} processed {group.Count()} returns on {group.Key.Date:yyyy-MM-dd} (limit {opt.MaxReturnsPerUserPerDay})."));
                }
            }

            var salesByUser = saleList
                .Where(s => s.UserId.HasValue)
                .GroupBy(s => s.UserId!.Value)
                .ToDictionary(g => g.Key, g => g.Count());
            foreach (var group in returnList.Where(r => r.UserId.HasValue).GroupBy(r => r.UserId!.Value))
            {
                if (salesByUser.TryGetValue(group.Key, out var saleCount)
                    && saleCount >= opt.MinSalesForReturnRate
                    && (decimal)group.Count() / saleCount > opt.MaxReturnRatePerUser)
                {
                    flags.Add(new AnomalyFlag(
                        "ExcessiveReturns", AnomalySeverity.Medium, group.Key, null, null,
                        group.Max(r => r.ReturnDate),
                        $"User {group.Key} return rate {group.Count()}/{saleCount} sales exceeds {opt.MaxReturnRatePerUser:P0}."));
                }
            }

            foreach (var group in saleList
                         .Where(s => s.UserId.HasValue
                                     && s.Status != null
                                     && CancelledStatuses.Contains(s.Status, StringComparer.OrdinalIgnoreCase))
                         .GroupBy(s => (s.UserId!.Value, s.SaleDate.Date)))
            {
                if (group.Count() > opt.MaxCancelledPerUserPerDay)
                {
                    flags.Add(new AnomalyFlag(
                        "CancelledSaleSpike", AnomalySeverity.Medium, group.Key.Value, null, null,
                        group.Key.Date,
                        $"User {group.Key.Value} cancelled/voided {group.Count()} sales on {group.Key.Date:yyyy-MM-dd} (limit {opt.MaxCancelledPerUserPerDay})."));
                }
            }

            foreach (var group in saleList
                         .Where(s => !string.IsNullOrWhiteSpace(s.InvoiceNo))
                         .GroupBy(s => s.InvoiceNo!, StringComparer.OrdinalIgnoreCase))
            {
                if (group.Count() > 1)
                {
                    var first = group.OrderBy(s => s.SaleDate).First();
                    flags.Add(new AnomalyFlag(
                        "DuplicateInvoiceNo", AnomalySeverity.High, first.UserId, first.SaleId, null,
                        first.SaleDate,
                        $"Invoice {group.Key} appears on {group.Count()} sales."));
                }
            }

            return flags
                .OrderByDescending(f => f.Severity)
                .ThenBy(f => f.OccurredAt)
                .ToList();
        }
    }
}
