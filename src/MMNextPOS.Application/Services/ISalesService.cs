using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public interface ISalesService
    {
        Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, CancellationToken cancellationToken = default);
        /// <summary>
        /// Creates a sale with an explicit tender amount and payment method. A zero tender amount
        /// records an on-account sale; cash tender above the total is recorded up to the total,
        /// with the excess treated as change by the caller.
        /// </summary>
        Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest payment, CancellationToken cancellationToken = default);
        /// <summary>Creates and commits a sale, returning the receipt content prepared for the cashier.</summary>
        Task<SaleCreationResult> CreateSaleWithReceiptAsync(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest payment, CancellationToken cancellationToken = default);
        /// <summary>Creates a sale and deletes the associated held draft in the same transaction.</summary>
        Task<SaleCreationResult> CreateSaleWithReceiptAsync(
            int heldDraftId,
            Sale sale,
            IEnumerable<SaleDetail> details,
            SalePaymentRequest payment,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Sale>> GetRecentSalesAsync(int count = 20, CancellationToken cancellationToken = default);
        Task<SaleDetail> AddSaleDetailAsync(int saleId, SaleDetail detail, CancellationToken cancellationToken = default);
        Task<Sale?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        /// <summary>Gets the original payment rows and any linked ledger reversal rows for a sale.</summary>
        Task<IReadOnlyList<Payment>> GetPaymentHistoryBySaleAsync(int saleId, CancellationToken cancellationToken = default);
        /// <summary>Gets payment and reversal ledger rows by their own payment dates.</summary>
        Task<IReadOnlyList<Payment>> GetPaymentHistoryByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        /// <summary>Gets the invoice balances linked to one sale for report reconciliation.</summary>
        Task<IReadOnlyList<Invoice>> GetInvoicesBySaleAsync(int saleId, CancellationToken cancellationToken = default);
        /// <summary>Gets non-deleted return history linked to one sale.</summary>
        Task<IReadOnlyList<SalesReturn>> GetSalesReturnsBySaleAsync(int saleId, CancellationToken cancellationToken = default);
        /// <summary>Gets posted returns by their own return dates.</summary>
        Task<IReadOnlyList<SalesReturn>> GetSalesReturnsByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        /// <summary>Reads cash change from the sale-creation audit record; null when it was not recorded.</summary>
        Task<decimal?> GetSaleChangeDueAsync(int saleId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets all sales with optional filtering.
        /// </summary>
        /// <param name="fromDate">Filter sales from this date (inclusive).</param>
        /// <param name="toDate">Filter sales to this date (inclusive).</param>
        /// <param name="customerId">Filter by customer ID.</param>
        /// <param name="status">Filter by sale status (e.g., "Completed", "Hold", "Voided").</param>
        /// <param name="locationId">Filter by location ID.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>Filtered list of sales.</returns>
        Task<IReadOnlyList<Sale>> GetAllAsync(
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets the sale details for a specific sale.
        /// </summary>
        Task<IReadOnlyList<SaleDetail>> GetSaleDetailsAsync(int saleId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalesReturnableLineInfo>> GetReturnableLinesAsync(int saleId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Processes a sales return/refund.
        /// </summary>
        /// <param name="returnRequest">The return request containing sale ID, items to return, and reason.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The created sales return.</returns>
        Task<SalesReturn> ProcessReturnAsync(SalesReturnRequest returnRequest, CancellationToken cancellationToken = default);

        /// <summary>
        /// Voids a completed sale, restoring stock and reversing customer outstanding.
        /// </summary>
        /// <param name="saleId">The ID of the sale to void.</param>
        /// <param name="reason">Reason for voiding the sale.</param>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>The voided sale.</returns>
        Task<Sale> VoidSaleAsync(int saleId, string reason, CancellationToken cancellationToken = default);

        /// <summary>
        /// Aggregates duplicate lines for the same product, summing quantities, discount amounts, and tax amounts.
        /// Validates that discount and tax amounts are non-negative.
        /// </summary>
        /// <param name="details">The sale details to aggregate.</param>
        /// <exception cref="ValidationException">Thrown if any DiscountAmount or TaxAmount is negative.</exception>
        Task AggregateDuplicateLines(IEnumerable<SaleDetail> details);

        /// <summary>
        /// Rounds UnitPrice, DiscountAmount, TaxAmount using MidpointRounding.ToEven (banker's rounding),
        /// then recomputes LineTotal = Quantity * UnitPrice - DiscountAmount + TaxAmount, rounded to 2dp.
        /// </summary>
        /// <param name="details">The sale details to round.</param>
        Task RoundLines(IEnumerable<SaleDetail> details);
    }

    /// <summary>Settlement details captured when a sale is completed.</summary>
    public sealed class SalePaymentRequest
    {
        /// <summary>Amount received from the customer. Zero means the sale is on account.</summary>
        public decimal AmountTendered { get; set; }

        /// <summary>Cash, Card, Mobile, or Bank.</summary>
        public string Method { get; set; } = "Cash";

        /// <summary>Optional receipt, transaction, or authorization reference.</summary>
        public string? ReferenceNo { get; set; }
    }

    public sealed class SalesReturnableLineInfo
    {
        public int SaleDetailId { get; init; }
        public int ProductId { get; init; }
        public int OriginalQuantity { get; init; }
        public int AlreadyReturnedQuantity { get; init; }
        public int AvailableQuantity { get; init; }
        public decimal UnitPrice { get; init; }
        public decimal OriginalLineTotal { get; init; }
    }

    /// <summary>
    /// Request object for processing a sales return.
    /// </summary>
    public class SalesReturnRequest
    {
        /// <summary>Stable idempotency key; reuse it when retrying the same return request.</summary>
        public Guid RequestId { get; set; } = Guid.NewGuid();
        public string? ReturnNo { get; set; }
        public int SaleId { get; set; }
        public int? CustomerId { get; set; }
        public string? Reason { get; set; }
        public List<SalesReturnLineRequest> Lines { get; set; } = new();
        public int? CreatedByUserId { get; set; }
        /// <summary>Optional local-ledger method label for reversals; does not call an external refund rail.</summary>
        public string? RefundMethod { get; set; }
    }

    /// <summary>
    /// Individual line item for a sales return request.
    /// </summary>
    public class SalesReturnLineRequest
    {
        public int SaleDetailId { get; set; }
        public int ProductId { get; set; }
        public int Quantity { get; set; }
        public decimal UnitPrice { get; set; }
        public string? Reason { get; set; }
    }
}
