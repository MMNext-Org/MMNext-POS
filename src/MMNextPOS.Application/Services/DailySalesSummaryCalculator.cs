using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Pure date-attribution logic for the daily sales summary. Sales, receipts,
    /// ledger reversals, and returns remain on the date each event occurred.
    /// </summary>
    public static class DailySalesSummaryCalculator
    {
        public static DailySalesSummaryTotals Calculate(
            DateTime reportDate,
            IEnumerable<Sale> sales,
            IEnumerable<Payment> payments,
            IEnumerable<SalesReturn> salesReturns)
        {
            if (sales == null) throw new ArgumentNullException(nameof(sales));
            if (payments == null) throw new ArgumentNullException(nameof(payments));
            if (salesReturns == null) throw new ArgumentNullException(nameof(salesReturns));

            var dayStart = reportDate.Date;
            var dayEnd = dayStart.AddDays(1);
            var daySales = sales
                .Where(sale => IsWithin(sale.SaleDate, dayStart, dayEnd) && IsPostedSaleStatus(sale.Status))
                .ToList();
            var dayPayments = payments
                .Where(payment => IsWithin(payment.PaymentDate, dayStart, dayEnd))
                .ToList();
            var postedReceipts = dayPayments.Where(IsCustomerReceipt).ToList();
            var dayReturns = salesReturns
                .Where(salesReturn => IsWithin(salesReturn.ReturnDate, dayStart, dayEnd)
                    && salesReturn.TotalAmount > 0m
                    && IsPostedReturn(salesReturn.Status))
                .ToList();
            var postedReturnAmountsBySale = dayReturns
                .GroupBy(salesReturn => salesReturn.SaleId)
                .ToDictionary(group => group.Key, group => group.Sum(salesReturn => salesReturn.TotalAmount));

            var balanceDueForSalesOpenedToday = daySales.Sum(sale => Math.Max(
                0m,
                sale.TotalAmount - postedReceipts
                    .Where(payment => payment.SaleId == sale.Id)
                    .Sum(payment => payment.Amount)
                    - postedReturnAmountsBySale.GetValueOrDefault(sale.Id)));

            return new DailySalesSummaryTotals
            {
                SalesCount = daySales.Count,
                GrossSales = daySales.Sum(sale => sale.TotalAmount),
                CashReceipts = postedReceipts
                    .Where(payment => string.Equals(payment.Method, "Cash", StringComparison.OrdinalIgnoreCase))
                    .Sum(payment => payment.Amount),
                OtherReceipts = postedReceipts
                    .Where(payment => !string.Equals(payment.Method, "Cash", StringComparison.OrdinalIgnoreCase))
                    .Sum(payment => payment.Amount),
                BalanceDueForSalesOpenedToday = balanceDueForSalesOpenedToday,
                LedgerOnlyPaymentReversals = dayPayments
                    .Where(IsLedgerOnlyReversal)
                    .Sum(payment => Math.Abs(payment.Amount)),
                ReturnsProcessed = dayReturns.Sum(salesReturn => salesReturn.TotalAmount)
            };
        }

        public static IReadOnlyList<Payment> GetPostedReceiptsForSaleOnDate(
            int saleId,
            DateTime reportDate,
            IEnumerable<Payment> payments)
        {
            if (payments == null) throw new ArgumentNullException(nameof(payments));
            var dayStart = reportDate.Date;
            var dayEnd = dayStart.AddDays(1);
            return payments
                .Where(payment => payment.SaleId == saleId
                    && IsWithin(payment.PaymentDate, dayStart, dayEnd)
                    && IsCustomerReceipt(payment))
                .ToList();
        }

        public static decimal GetPostedReturnAmountForSaleOnDate(
            int saleId,
            DateTime reportDate,
            IEnumerable<SalesReturn> salesReturns)
        {
            if (salesReturns == null) throw new ArgumentNullException(nameof(salesReturns));
            var dayStart = reportDate.Date;
            var dayEnd = dayStart.AddDays(1);
            return salesReturns
                .Where(salesReturn => salesReturn.SaleId == saleId
                    && IsWithin(salesReturn.ReturnDate, dayStart, dayEnd)
                    && salesReturn.TotalAmount > 0m
                    && IsPostedReturn(salesReturn.Status))
                .Sum(salesReturn => salesReturn.TotalAmount);
        }

        private static bool IsWithin(DateTime value, DateTime dayStart, DateTime dayEnd) =>
            value >= dayStart && value < dayEnd;

        public static bool IsPostedSaleStatus(string? status) =>
            string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "PartiallyReturned", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "Returned", StringComparison.OrdinalIgnoreCase);

        private static bool IsPostedReturn(string? status) =>
            string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase);

        private static bool IsPostedReceipt(Payment payment) =>
            payment.Amount > 0m
            && (string.Equals(payment.Status, "Cleared", StringComparison.OrdinalIgnoreCase)
                || string.Equals(payment.Status, "Completed", StringComparison.OrdinalIgnoreCase));

        private static bool IsCustomerReceipt(Payment payment) =>
            IsCustomerPayment(payment) && IsPostedReceipt(payment);

        private static bool IsCustomerPayment(Payment payment) =>
            string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)
            && !payment.SupplierId.HasValue
            && !payment.PurchaseId.HasValue;

        private static bool IsLedgerOnlyReversal(Payment payment) =>
            IsCustomerPayment(payment)
            && payment.Amount < 0m
            && string.Equals(payment.Status, "Reversed", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class DailySalesSummaryTotals
    {
        public int SalesCount { get; init; }
        public decimal GrossSales { get; init; }
        public decimal CashReceipts { get; init; }
        public decimal OtherReceipts { get; init; }
        public decimal BalanceDueForSalesOpenedToday { get; init; }
        public decimal LedgerOnlyPaymentReversals { get; init; }
        public decimal ReturnsProcessed { get; init; }
    }
}
