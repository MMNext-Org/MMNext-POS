using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Read-only financial summary for reprints. Return value, payment reversals, and invoice
    /// receivable are kept separate so the same return is never subtracted twice from the due.
    /// </summary>
    public static class SaleFinancialSummaryCalculator
    {
        public static SaleFinancialSummary Calculate(
            Sale sale,
            IEnumerable<Invoice> invoices,
            IEnumerable<SalesReturn> returns,
            IEnumerable<Payment> paymentHistory)
        {
            ArgumentNullException.ThrowIfNull(sale);
            ArgumentNullException.ThrowIfNull(invoices);
            ArgumentNullException.ThrowIfNull(returns);
            ArgumentNullException.ThrowIfNull(paymentHistory);

            var saleInvoices = invoices.Where(invoice => invoice.SaleId == sale.Id).ToList();
            var saleReturns = returns
                .Where(returnRecord => returnRecord.SaleId == sale.Id
                    && returnRecord.TotalAmount > 0m
                    && IsPostedReturn(returnRecord.Status))
                .ToList();
            var salePayments = paymentHistory.Where(payment => payment.SaleId == sale.Id).ToList();

            var grossSale = Math.Max(0m, sale.TotalAmount);
            var returnedAmount = saleReturns.Sum(returnRecord => returnRecord.TotalAmount);
            var netSale = Math.Max(0m, grossSale - returnedAmount);
            var amountReceived = salePayments
                .Where(IsPostedPayment)
                .Sum(payment => payment.Amount);
            var amountReversed = salePayments
                .Where(payment => payment.Amount < 0m
                    && string.Equals(payment.Status, "Reversed", StringComparison.OrdinalIgnoreCase))
                .Sum(payment => Math.Abs(payment.Amount));
            var netPaid = Math.Max(0m, amountReceived - amountReversed);

            var invoiceAmountDue = saleInvoices.Sum(invoice => Math.Max(0m, invoice.AmountDue));
            var isClosed = string.Equals(sale.Status, "Returned", StringComparison.OrdinalIgnoreCase)
                || string.Equals(sale.Status, "Voided", StringComparison.OrdinalIgnoreCase);
            var balanceDue = isClosed ? 0m : Math.Max(0m, netSale - netPaid);

            return new SaleFinancialSummary
            {
                GrossSale = grossSale,
                ReturnedAmount = returnedAmount,
                NetSale = netSale,
                AmountReceived = amountReceived,
                AmountReversed = amountReversed,
                NetPaid = netPaid,
                InvoiceAmountDue = invoiceAmountDue,
                InvoiceBalanceVariance = balanceDue - invoiceAmountDue,
                BalanceDue = balanceDue,
                SaleStatus = string.IsNullOrWhiteSpace(sale.Status) ? "Unknown" : sale.Status.Trim()
            };
        }

        private static bool IsPostedPayment(Payment payment) =>
            payment.Amount > 0m
            && (string.Equals(payment.Status, "Cleared", StringComparison.OrdinalIgnoreCase)
                || string.Equals(payment.Status, "Completed", StringComparison.OrdinalIgnoreCase));

        private static bool IsPostedReturn(string? status) =>
            string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class SaleFinancialSummary
    {
        public decimal GrossSale { get; init; }
        public decimal ReturnedAmount { get; init; }
        public decimal NetSale { get; init; }
        public decimal AmountReceived { get; init; }
        public decimal AmountReversed { get; init; }
        public decimal NetPaid { get; init; }
        /// <summary>Stored invoice balance, retained for reconciliation against the live ledger.</summary>
        public decimal InvoiceAmountDue { get; init; }
        /// <summary>Positive when the ledger-derived due exceeds the stored invoice balance.</summary>
        public decimal InvoiceBalanceVariance { get; init; }
        public decimal BalanceDue { get; init; }
        public string SaleStatus { get; init; } = "Unknown";
    }
}
