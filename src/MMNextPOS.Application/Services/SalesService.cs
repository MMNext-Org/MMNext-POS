using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MySqlConnector;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.Application.Services;

namespace MMNextPOS.Application.Services
{
    public class SalesService : ISalesService
    {
        private readonly ISaleRepository _saleRepo;
        private readonly ISaleDetailRepository _saleDetailRepo;
        private readonly IProductRepository _productRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly IStockMovementService _stockMovementService;
        private readonly IInvoiceNumberGenerator _invoiceNumberGenerator;
        private readonly IInvoiceService _invoiceService;
        private readonly IOutstandingService _outstandingService;
        private readonly ISalesReturnRepository _salesReturnRepo;
        private readonly ISalesReturnDetailRepository _salesReturnDetailRepo;
        private readonly IReturnNumberGenerator _returnNumberGenerator;
        private readonly IPaymentService _paymentService;
        private readonly IPaymentRepository _paymentRepository;
        private readonly IChangeDateLogRepository _changeDateLogRepository;
        private readonly ITaxRateService _taxRateService;
        private readonly ISalePrintService _salePrintService;
        private readonly ISaleTempService? _saleTempService;

        public SalesService(
            ISaleRepository saleRepo,
            ISaleDetailRepository saleDetailRepo,
            IProductRepository productRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            IStockMovementService stockMovementService,
            IInvoiceNumberGenerator invoiceNumberGenerator,
            IInvoiceService invoiceService,
            IOutstandingService outstandingService,
            ISalesReturnRepository salesReturnRepo,
            ISalesReturnDetailRepository salesReturnDetailRepo,
            IReturnNumberGenerator returnNumberGenerator,
            IPaymentService paymentService,
            IPaymentRepository paymentRepository,
            IChangeDateLogRepository changeDateLogRepository,
            ITaxRateService taxRateService,
            ISalePrintService salePrintService,
            ISaleTempService? saleTempService = null)
        {
            _saleRepo = saleRepo ?? throw new ArgumentNullException(nameof(saleRepo));
            _saleDetailRepo = saleDetailRepo ?? throw new ArgumentNullException(nameof(saleDetailRepo));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _stockMovementService = stockMovementService ?? throw new ArgumentNullException(nameof(stockMovementService));
            _invoiceNumberGenerator = invoiceNumberGenerator ?? throw new ArgumentNullException(nameof(invoiceNumberGenerator));
            _invoiceService = invoiceService ?? throw new ArgumentNullException(nameof(invoiceService));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _salesReturnRepo = salesReturnRepo ?? throw new ArgumentNullException(nameof(salesReturnRepo));
            _salesReturnDetailRepo = salesReturnDetailRepo ?? throw new ArgumentNullException(nameof(salesReturnDetailRepo));
            _returnNumberGenerator = returnNumberGenerator ?? throw new ArgumentNullException(nameof(returnNumberGenerator));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _paymentRepository = paymentRepository ?? throw new ArgumentNullException(nameof(paymentRepository));
            _changeDateLogRepository = changeDateLogRepository ?? throw new ArgumentNullException(nameof(changeDateLogRepository));
            _taxRateService = taxRateService ?? throw new ArgumentNullException(nameof(taxRateService));
            _salePrintService = salePrintService ?? throw new ArgumentNullException(nameof(salePrintService));
            _saleTempService = saleTempService;
        }

        /// <inheritdoc />
        public Task AggregateDuplicateLines(IEnumerable<SaleDetail> details)
        {
            var list = details as IList<SaleDetail> ?? details.ToList();
            var result = AggregateDuplicateLines(list);
            // Return task - this is a helper, the actual aggregation happens in CreateSaleAsync
            return Task.CompletedTask;
        }

        /// <inheritdoc />
        public Task RoundLines(IEnumerable<SaleDetail> details)
        {
            var list = details as IList<SaleDetail> ?? details.ToList();
            RoundLines(list);
            return Task.CompletedTask;
        }

        public async Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, CancellationToken cancellationToken = default)
        {
            // Existing callers retain the established default: a sale is paid in full by cash.
            return (await CreateSaleAsyncCore(sale, details, payment: null, cancellationToken).ConfigureAwait(false)).Sale;
        }

        public async Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            return (await CreateSaleAsyncCore(sale, details, payment, cancellationToken).ConfigureAwait(false)).Sale;
        }

        public Task<SaleCreationResult> CreateSaleWithReceiptAsync(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            return CreateSaleAsyncCore(sale, details, payment, cancellationToken);
        }

        /// <summary>Creates a sale and removes its held draft within the same Unit-of-Work transaction.</summary>
        public Task<SaleCreationResult> CreateSaleWithReceiptAsync(
            int heldDraftId,
            Sale sale,
            IEnumerable<SaleDetail> details,
            SalePaymentRequest payment,
            CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            if (heldDraftId <= 0) throw new ArgumentOutOfRangeException(nameof(heldDraftId));
            if (_saleTempService is null)
                throw new InvalidOperationException("Held-draft finalization requires the SaleTemp service.");

            return CreateSaleAsyncCore(sale, details, payment, cancellationToken, heldDraftId);
        }

        private async Task<SaleCreationResult> CreateSaleAsyncCore(
            Sale sale,
            IEnumerable<SaleDetail> details,
            SalePaymentRequest? payment,
            CancellationToken cancellationToken,
            int? heldDraftId = null)
        {
            if (sale == null) throw new ArgumentNullException(nameof(sale));
            if (details == null) throw new ArgumentNullException(nameof(details));

            var detailList = details as IList<SaleDetail> ?? details.ToList();
            if (detailList.Count == 0)
            {
                throw new ValidationException("A sale must have at least one line item.");
            }

            string? requestKey = null;
            if (sale.RequestKey is not null)
            {
                if (!Guid.TryParse(sale.RequestKey, out var parsedRequestKey) || parsedRequestKey == Guid.Empty)
                {
                    throw new ValidationException("Sale request key must be a non-empty GUID.");
                }

                requestKey = parsedRequestKey.ToString("N");
            }

            sale.RequestKey = requestKey;
            sale.RequestHash = null;
            if (sale.SaleDate == default)
            {
                sale.SaleDate = DateTime.UtcNow;
            }
            if (string.IsNullOrWhiteSpace(sale.Status))
            {
                sale.Status = "Completed";
            }
            if (sale.CustomerId.GetValueOrDefault() <= 0)
            {
                sale.CustomerId = null;
            }

            string? requestHash = null;
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                if (requestKey is not null)
                {
                    requestHash = ComputeSaleRequestHash(sale, detailList, payment);
                    sale.RequestHash = requestHash;
                    var existingSale = await _saleRepo.GetByRequestKeyAsync(requestKey, cancellationToken).ConfigureAwait(false);
                    if (existingSale != null)
                    {
                        EnsureSameSaleRequest(existingSale, requestHash);
                        await DeleteHeldDraftWithinTransactionAsync(heldDraftId, cancellationToken).ConfigureAwait(false);
                        await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                        return await CreateReplayResultAsync(existingSale, cancellationToken).ConfigureAwait(false);
                    }
                }

                // 1) Aggregate duplicate lines (same ProductId → sum Quantity, last UnitPrice wins).
                var aggregated = AggregateDuplicateLines(detailList);

                // 2) Apply tax rates based on customer type/jurisdiction if not explicitly set.
                //    Only applies when TaxAmount is 0 (not explicitly provided by scanner/override).
                if (sale.CustomerId.GetValueOrDefault() > 0)
                {
                    var taxRate = await _taxRateService.GetTaxRateForCustomerAsync(sale.CustomerId.GetValueOrDefault(), cancellationToken).ConfigureAwait(false);
                    if (taxRate > 0m)
                    {
                        foreach (var d in aggregated)
                        {
                            if (d.TaxAmount == 0m)
                            {
                                // Calculate tax on (Quantity * UnitPrice - DiscountAmount)
                                var taxableAmount = d.Quantity * d.UnitPrice - d.DiscountAmount;
                                if (taxableAmount > 0m)
                                {
                                    d.TaxAmount = Math.Round(taxableAmount * taxRate, 2, MidpointRounding.ToEven);
                                }
                            }
                        }
                    }
                }

                // 3) Round money per line (banker's half-even) and sum for the header.
                var rounded = RoundLines(aggregated);
                sale.TotalAmount = rounded.Sum(l => l.LineTotal);

                // A sale can be paid in full, partially paid, or placed on account. Cash
                // tender above the total is recorded only up to the amount due; the excess
                // is change and must not become customer credit or a payment receipt.
                var rawAmountTendered = payment?.AmountTendered ?? sale.TotalAmount;
                if (rawAmountTendered < 0m)
                {
                    throw new ValidationException("Payment amount cannot be negative.");
                }
                var amountTendered = Math.Round(rawAmountTendered, 2, MidpointRounding.ToEven);
                var requestedPaymentMethod = (payment?.Method ?? "Cash").Trim();
                var paymentMethod = new[] { "Cash", "Card", "Mobile", "Bank" }
                    .FirstOrDefault(method => method.Equals(requestedPaymentMethod, StringComparison.OrdinalIgnoreCase));
                if (paymentMethod == null)
                {
                    throw new ValidationException("Payment method must be Cash, Card, Mobile, or Bank.");
                }
                if (amountTendered > sale.TotalAmount && !paymentMethod.Equals("Cash", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ValidationException("Non-cash payment cannot exceed the sale total.");
                }

                var amountPaid = Math.Min(amountTendered, sale.TotalAmount);
                var balanceDue = sale.TotalAmount - amountPaid;
                var changeDue = amountTendered - amountPaid;
                if (balanceDue > 0m && sale.CustomerId.GetValueOrDefault() <= 0)
                {
                    throw new ValidationException("Select a customer to save an unpaid balance. Walk-in sales must be paid in full.");
                }

                // Keep the established ordering for legacy callers without an idempotency key.
                // Keyed requests must instead insert the unique claim before reserving stock.
                if (requestKey is null)
                {
                    await ReserveSaleStockAsync(rounded, cancellationToken).ConfigureAwait(false);
                }

                // Reserve the invoice number in the active transaction and persist it with
                // the sale header so downstream receipts and invoice rows share one value.
                var invoiceNo = await _invoiceNumberGenerator.NextAsync("INV", cancellationToken).ConfigureAwait(false);
                sale.InvoiceNo = invoiceNo;

                // 4) Persist sale header + details.
                var createdSale = await _saleRepo.CreateSaleWithDetailsAsync(sale, rounded, cancellationToken).ConfigureAwait(false);

                // The repository persists detail rows but returns the sale header object.
                // Preserve the rounded lines for downstream receipt formatting.
                createdSale.SaleDetails = rounded;

                // The unique sale row is now the idempotency claim. Keyed submissions
                // reserve stock only after that claim so concurrent retries cannot fail
                // on stock before the unique-key race is resolved.
                if (requestKey is not null)
                {
                    await ReserveSaleStockAsync(rounded, cancellationToken).ConfigureAwait(false);
                }

                // 5) Stock movement header + one detail per sale line.
                await _stockMovementService.AddSaleMovementAsync(createdSale, (IReadOnlyList<SaleDetail>)rounded, createdByUserId: null, cancellationToken).ConfigureAwait(false);

                // 6) Create the invoice row linked back to the sale header.
                var invoice = new Invoice
                {
                    InvoiceNo = invoiceNo,
                    SaleId = createdSale.Id,
                    CustomerId = createdSale.CustomerId,
                    InvoiceDate = createdSale.SaleDate,
                    AmountDue = balanceDue,
                    Status = balanceDue == 0m ? "Paid" : "Active"
                };
                await _invoiceService.AddAsync(invoice, cancellationToken).ConfigureAwait(false);
                // The Sale entity does not currently carry InvoiceId; the link is
                // preserved via the Invoice row's SaleId FK. Tests verify the
                // Invoice.SaleId, not a back-reference on Sale.

                // Record the amount actually applied to the invoice. Cash change is not
                // counted as a payment and is returned to the customer by the cashier.
                if (amountPaid > 0m)
                {
                    var paymentRecord = new Payment
                    {
                        PaymentNo = $"PAY-{invoiceNo}",
                        PaymentType = "Customer",
                        SaleId = createdSale.Id,
                        CustomerId = createdSale.CustomerId.GetValueOrDefault() > 0 ? createdSale.CustomerId : null,
                        Amount = amountPaid,
                        Method = paymentMethod,
                        ReferenceNo = payment?.ReferenceNo,
                        PaymentDate = createdSale.SaleDate,
                        Status = "Cleared",
                        Description = $"Payment for sale {invoiceNo}"
                    };
                    await _paymentService.AddInitialSalePaymentAsync(paymentRecord, cancellationToken).ConfigureAwait(false);
                }

                // Only the unpaid remainder remains in accounts receivable. This avoids
                // recording both a full cash receipt and a full-value customer debt.
                if (createdSale.CustomerId.GetValueOrDefault() > 0 && balanceDue > 0m)
                {
                    var open = new CustomerOutstanding
                    {
                        CustomerId = createdSale.CustomerId.GetValueOrDefault(),
                        SaleId = createdSale.Id,
                        TransactionDate = createdSale.SaleDate,
                        DebitAmount = createdSale.TotalAmount,
                        CreditAmount = amountPaid,
                        Balance = balanceDue,
                        Description = $"Auto from sale {createdSale.Id} / invoice {invoiceNo}",
                        Status = "Open"
                    };
                    await _outstandingService.AddCustomerOutstandingAsync(open, cancellationToken).ConfigureAwait(false);
                }

                // 8) Audit INSIDE the transaction. A failure here rolls back the sale,
                //    so the audit row and the business write are atomic.
                await _auditService.LogRequiredAsync(
                    entityName: nameof(Sale),
                    entityId: createdSale.Id,
                    action: "Create",
                    oldValues: null,
                    newValues: new
                    {
                        SaleId = createdSale.Id,
                        InvoiceNo = invoiceNo,
                        CustomerId = createdSale.CustomerId,
                        TotalAmount = createdSale.TotalAmount,
                        AmountPaid = amountPaid,
                        BalanceDue = balanceDue,
                        ChangeDue = changeDue,
                        PaymentMethod = paymentMethod,
                        LineCount = rounded.Count
                    },
                    userId: null,
                    userName: null,
                    description: $"Sale {invoiceNo} posted: {rounded.Count} lines, total {createdSale.TotalAmount:C2}, paid {amountPaid:C2}, due {balanceDue:C2}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // Generate receipt content while the transaction is still open. The caller
                // receives it only after the sale and its related records commit successfully.
                var receiptSettlement = new SaleReceiptSettlement(
                    amountTendered,
                    amountPaid,
                    balanceDue,
                    changeDue,
                    paymentMethod);
                var printOutput = await _salePrintService.GenerateSalePrintAsync(createdSale, receiptSettlement).ConfigureAwait(false);
                if (requestKey is not null)
                {
                    await _saleRepo.SaveReceiptTextAsync(createdSale.Id, printOutput, cancellationToken).ConfigureAwait(false);
                    createdSale.ReceiptText = printOutput;
                }

                await DeleteHeldDraftWithinTransactionAsync(heldDraftId, cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new SaleCreationResult(createdSale, printOutput);
            }
            catch (MySqlException failure) when (
                requestKey is not null
                && failure.Number == 1062
                && failure.Message.Contains("UX_Sales_RequestKey", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["RollbackFailure"] = rollbackFailure;
                    throw;
                }

                var existingSale = await _saleRepo.GetByRequestKeyAsync(requestKey, CancellationToken.None).ConfigureAwait(false);
                if (existingSale == null)
                {
                    throw;
                }

                EnsureSameSaleRequest(existingSale, requestHash!);
                await DeleteHeldDraftAfterUniqueKeyRaceAsync(heldDraftId).ConfigureAwait(false);
                return await CreateReplayResultAsync(existingSale, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["RollbackFailure"] = rollbackFailure;
                }

                throw;
            }
        }

        private Task DeleteHeldDraftWithinTransactionAsync(int? heldDraftId, CancellationToken cancellationToken)
        {
            if (!heldDraftId.HasValue)
                return Task.CompletedTask;

            var saleTempService = _saleTempService
                ?? throw new InvalidOperationException("Held-draft finalization requires the SaleTemp service.");
            return saleTempService.DeleteWithinTransactionAsync(heldDraftId.Value, cancellationToken);
        }

        private async Task DeleteHeldDraftAfterUniqueKeyRaceAsync(int? heldDraftId)
        {
            if (!heldDraftId.HasValue)
                return;

            var cleanupToken = CancellationToken.None;
            await _unitOfWork.BeginTransactionAsync(cleanupToken).ConfigureAwait(false);
            try
            {
                await DeleteHeldDraftWithinTransactionAsync(heldDraftId, cleanupToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cleanupToken).ConfigureAwait(false);
            }
            catch (Exception cleanupFailure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(cleanupToken).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    cleanupFailure.Data["RollbackFailure"] = rollbackFailure;
                }

                throw;
            }
        }

        private async Task ReserveSaleStockAsync(IEnumerable<SaleDetail> details, CancellationToken cancellationToken)
        {
            // Generic inventory mutations lock product rows in ascending ID order.
            // Keep that lock order here without changing the persisted sale-line order.
            foreach (var detail in details.OrderBy(detail => detail.ProductId))
            {
                var reserved = await _productRepo.TryDecrementStockAsync(
                    detail.ProductId, detail.Quantity, 1, "Sale", cancellationToken).ConfigureAwait(false);
                if (reserved)
                {
                    continue;
                }

                var product = await _productRepo.GetByIdAsync(detail.ProductId, cancellationToken).ConfigureAwait(false);
                if (product == null)
                {
                    throw new ValidationException($"Product {detail.ProductId} not found.");
                }
                if (!product.IsActive || product.IsDeleted)
                {
                    throw new ValidationException($"Product {product.Name} is inactive or deleted and cannot be sold.");
                }
                throw new InsufficientStockException($"Insufficient stock for product {product.Name}.");
            }
        }

        public Task<IReadOnlyList<Sale>> GetRecentSalesAsync(int count = 20, CancellationToken cancellationToken = default)
        {
            return _saleRepo.GetRecentAsync(count, cancellationToken);
        }

        public async Task<SaleDetail> AddSaleDetailAsync(int saleId, SaleDetail detail, CancellationToken cancellationToken = default)
        {
            // Single-detail convenience that routes through the same hardened path.
            var sale = new Sale
            {
                Id = 0,
                CustomerId = 0,
                SaleDate = DateTime.UtcNow,
                TotalAmount = detail.UnitPrice * detail.Quantity,
                Status = "Completed"
            };

            var created = await CreateSaleAsync(sale, new[] { detail }, cancellationToken).ConfigureAwait(false);

            detail.SaleId = created.Id;
            return detail;
        }

        public Task<Sale?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _saleRepo.GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetPaymentHistoryBySaleAsync(int saleId, CancellationToken cancellationToken = default)
        {
            return _paymentService.GetBySaleAsync(saleId, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetPaymentHistoryByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            return _paymentService.GetByDateRangeAsync(fromDate, toDate, cancellationToken);
        }

        public Task<IReadOnlyList<Invoice>> GetInvoicesBySaleAsync(int saleId, CancellationToken cancellationToken = default)
        {
            return _invoiceService.GetBySaleIdAsync(saleId, cancellationToken);
        }

        public Task<IReadOnlyList<SalesReturn>> GetSalesReturnsBySaleAsync(int saleId, CancellationToken cancellationToken = default)
        {
            return _salesReturnRepo.GetBySaleIdAsync(saleId, cancellationToken);
        }

        public Task<IReadOnlyList<SalesReturn>> GetSalesReturnsByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            return _salesReturnRepo.GetByDateRangeAsync(fromDate, toDate, cancellationToken);
        }

        public async Task<decimal?> GetSaleChangeDueAsync(int saleId, CancellationToken cancellationToken = default)
        {
            var audit = await _changeDateLogRepository.GetLatestByEntityAsync(
                nameof(Sale), saleId, "Create", cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(audit?.NewValues))
                return null;

            try
            {
                using var document = JsonDocument.Parse(audit.NewValues);
                return document.RootElement.TryGetProperty("ChangeDue", out var changeDue)
                    && changeDue.TryGetDecimal(out var amount)
                    ? amount
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        public Task<IReadOnlyList<Sale>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return GetAllAsync(null, null, null, null, null, cancellationToken);
        }

        public async Task<IReadOnlyList<Sale>> GetAllAsync(
            DateTime? fromDate = null,
            DateTime? toDate = null,
            int? customerId = null,
            string? status = null,
            int? locationId = null,
            CancellationToken cancellationToken = default)
        {
            var allSales = await _saleRepo.GetAllAsync(cancellationToken);

            var filtered = allSales.AsQueryable();

            if (fromDate.HasValue)
            {
                filtered = filtered.Where(s => s.SaleDate >= fromDate.Value);
            }

            if (toDate.HasValue)
            {
                // "To this date (inclusive)": date-only callers expect the whole day included.
                filtered = filtered.Where(s => s.SaleDate < toDate.Value.Date.AddDays(1));
            }

            if (customerId.HasValue)
            {
                filtered = filtered.Where(s => s.CustomerId == customerId.Value);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                filtered = filtered.Where(s => s.Status != null && s.Status.Equals(status, StringComparison.OrdinalIgnoreCase));
            }

            if (locationId.HasValue)
            {
                filtered = filtered.Where(s => s.LocationId == locationId.Value);
            }

            return filtered.OrderByDescending(s => s.SaleDate).ToList();
        }

        public async Task<IReadOnlyList<SaleDetail>> GetSaleDetailsAsync(int saleId, CancellationToken cancellationToken = default)
        {
            return await _saleDetailRepo.GetBySaleIdAsync(saleId, cancellationToken);
        }

        public async Task<IReadOnlyList<SalesReturnableLineInfo>> GetReturnableLinesAsync(int saleId, CancellationToken cancellationToken = default)
        {
            var sale = await _saleRepo.GetByIdAsync(saleId, cancellationToken).ConfigureAwait(false);
            if (sale == null) throw new ValidationException($"Sale {saleId} not found.");
            if (!IsReturnableSaleStatus(sale.Status))
                throw new ValidationException($"Sale {saleId} with status '{sale.Status ?? "unknown"}' is not returnable.");

            var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false);
            var previousReturns = await _salesReturnDetailRepo.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false)
                ?? Array.Empty<SalesReturnDetail>();
            var returnedByLine = previousReturns
                .GroupBy(detail => detail.SaleDetailId)
                .ToDictionary(group => group.Key, group => group.Sum(detail => detail.Quantity));

            return saleDetails
                .Select(detail => new SalesReturnableLineInfo
                {
                    SaleDetailId = detail.Id,
                    ProductId = detail.ProductId,
                    OriginalQuantity = detail.Quantity,
                    AlreadyReturnedQuantity = returnedByLine.GetValueOrDefault(detail.Id),
                    AvailableQuantity = Math.Max(0, detail.Quantity - returnedByLine.GetValueOrDefault(detail.Id)),
                    UnitPrice = detail.UnitPrice,
                    OriginalLineTotal = GetOriginalSaleLineTotal(detail)
                })
                .Where(line => line.AvailableQuantity > 0)
                .ToList();
        }

        /// <summary>
        /// Combines repeated lines for the same product into one line. The
        /// last-seen UnitPrice wins, and quantities, discounts, and taxes are summed.
        /// Throws if any line has a non-positive quantity.
        /// </summary>
        public static IList<SaleDetail> AggregateDuplicateLines(IList<SaleDetail> input)
        {
            var byProduct = new Dictionary<int, SaleDetail>();
            var order = new List<int>();
            foreach (var d in input)
            {
                if (d.Quantity <= 0)
                {
                    throw new ValidationException("Line quantity must be positive.");
                }
                if (d.UnitPrice < 0m)
                {
                    throw new ValidationException("Line unit price must be non-negative.");
                }
                if (d.DiscountAmount < 0m)
                {
                    throw new ValidationException("Line discount amount must be non-negative.");
                }
                if (d.TaxAmount < 0m)
                {
                    throw new ValidationException("Line tax amount must be non-negative.");
                }
                // Reject >100% discount (discount exceeds line subtotal before tax)
                var lineSubtotal = d.Quantity * d.UnitPrice;
                if (d.DiscountAmount > lineSubtotal)
                {
                    throw new ValidationException($"Line discount amount ({d.DiscountAmount:C2}) cannot exceed line subtotal ({lineSubtotal:C2}).");
                }
                if (byProduct.TryGetValue(d.ProductId, out var existing))
                {
                    existing.Quantity += d.Quantity;
                    existing.UnitPrice = d.UnitPrice;
                    existing.DiscountAmount += d.DiscountAmount;
                    existing.TaxAmount += d.TaxAmount;
                    existing.Product ??= d.Product;
                }
                else
                {
                    byProduct[d.ProductId] = new SaleDetail
                    {
                        ProductId = d.ProductId,
                        Quantity = d.Quantity,
                        UnitPrice = d.UnitPrice,
                        DiscountAmount = d.DiscountAmount,
                        TaxAmount = d.TaxAmount,
                        Product = d.Product
                    };
                    order.Add(d.ProductId);
                }
            }
            return order.Select(pid => byProduct[pid]).ToList();
        }

        /// <summary>
        /// Rounds each line's monetary fields to 2 decimal places using
        /// banker's half-even (MidpointRounding.ToEven). Calculates LineTotal.
        /// Returns the same input list (in-place rounding).
        /// </summary>
        public static IList<SaleDetail> RoundLines(IList<SaleDetail> input)
        {
            foreach (var d in input)
            {
                d.UnitPrice = Math.Round(d.UnitPrice, 2, MidpointRounding.ToEven);
                d.DiscountAmount = Math.Round(d.DiscountAmount, 2, MidpointRounding.ToEven);
                d.TaxAmount = Math.Round(d.TaxAmount, 2, MidpointRounding.ToEven);
                d.LineTotal = d.CalculateLineTotal();
                d.LineTotal = Math.Round(d.LineTotal, 2, MidpointRounding.ToEven);
            }
            return input;
        }

        /// <inheritdoc />
        public async Task<SalesReturn> ProcessReturnAsync(SalesReturnRequest returnRequest, CancellationToken cancellationToken = default)
        {
            if (returnRequest == null) throw new ArgumentNullException(nameof(returnRequest));
            if (returnRequest.SaleId <= 0) throw new ValidationException("A valid original sale is required.");
            if (returnRequest.RequestId == Guid.Empty) throw new ValidationException("A stable return request ID is required for safe retries.");

            var lines = NormalizeReturnLines(returnRequest.Lines);
            var refundMethod = NormalizeReturnRefundMethod(returnRequest.RefundMethod);
            var reason = string.IsNullOrWhiteSpace(returnRequest.Reason) ? "Customer return" : returnRequest.Reason.Trim();
            var requestKey = returnRequest.RequestId.ToString("N");
            var requestHash = ComputeReturnRequestHash(returnRequest.SaleId, lines, reason, refundMethod);

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existingRequest = await _salesReturnRepo.GetByRequestKeyAsync(requestKey, cancellationToken).ConfigureAwait(false);
                if (existingRequest != null)
                {
                    if (!string.Equals(existingRequest.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase))
                        throw new ValidationException("This return request ID was already used with different return details.");
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return existingRequest;
                }

                var sale = await _saleRepo.GetByIdAsync(returnRequest.SaleId, cancellationToken).ConfigureAwait(false);
                if (sale == null) throw new ValidationException($"Sale {returnRequest.SaleId} not found.");
                if (!IsReturnableSaleStatus(sale.Status))
                    throw new ValidationException($"Cannot return a sale with status '{sale.Status ?? "unknown"}'. Only completed or partially returned sales can be returned.");

                // This conditional write is the serialization point shared with voiding and other returns.
                if (!await _saleRepo.TryTransitionStatusAsync(sale.Id, sale.Status, "ReturnProcessing", cancellationToken).ConfigureAwait(false))
                    throw new ValidationException($"Sale {sale.Id} changed while the return was being started. Reload it and retry.");

                var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(sale.Id, cancellationToken).ConfigureAwait(false);
                if (saleDetails.Count == 0) throw new ValidationException("The original sale has no sale lines to return.");
                var previousReturnDetails = await _salesReturnDetailRepo.GetBySaleIdAsync(sale.Id, cancellationToken).ConfigureAwait(false);
                var previousBySaleDetail = previousReturnDetails.ToLookup(detail => detail.SaleDetailId);
                var processedLines = new List<(SaleDetail Original, int Quantity, decimal LineTotal, string? Reason)>();

                foreach (var requestedLine in lines)
                {
                    var original = saleDetails.FirstOrDefault(detail => detail.Id == requestedLine.SaleDetailId);
                    if (original == null)
                        throw new ValidationException($"Sale detail {requestedLine.SaleDetailId} does not belong to sale {sale.Id}.");
                    if (original.Quantity <= 0 || original.UnitPrice < 0m)
                        throw new ValidationException($"Sale detail {original.Id} has invalid original quantity or price.");

                    var previousLines = previousBySaleDetail[original.Id].ToList();
                    var alreadyReturnedQuantity = previousLines.Sum(detail => detail.Quantity);
                    if (alreadyReturnedQuantity > original.Quantity)
                        throw new ValidationException($"Return history for sale detail {original.Id} exceeds the quantity sold; reconcile it before processing another return.");
                    var available = original.Quantity - alreadyReturnedQuantity;
                    if (requestedLine.Quantity > available)
                        throw new ValidationException($"Cannot return {requestedLine.Quantity} units of sale detail {original.Id}; only {available} remain available.");

                    var originalLineTotal = GetOriginalSaleLineTotal(original);
                    var previouslyReturnedAmount = previousLines.Sum(detail =>
                        detail.LineTotal != 0m
                            ? detail.LineTotal
                            : Math.Round(detail.Quantity * detail.UnitPrice, 2, MidpointRounding.ToEven));
                    var cumulativeQuantity = alreadyReturnedQuantity + requestedLine.Quantity;
                    var cumulativeAmount = cumulativeQuantity == original.Quantity
                        ? originalLineTotal
                        : Math.Round(originalLineTotal * cumulativeQuantity / original.Quantity, 2, MidpointRounding.ToEven);
                    var returnLineAmount = Math.Round(cumulativeAmount - previouslyReturnedAmount, 2, MidpointRounding.ToEven);
                    if (returnLineAmount < 0m)
                        throw new ValidationException($"Return history for sale detail {original.Id} exceeds its authoritative sale value; reconcile it before proceeding.");

                    processedLines.Add((original, requestedLine.Quantity, returnLineAmount, requestedLine.Reason));
                }

                var totalReturnAmount = Math.Round(processedLines.Sum(line => line.LineTotal), 2, MidpointRounding.ToEven);
                var returnDate = DateTime.UtcNow;
                var returnNo = await _returnNumberGenerator.NextAsync("RET", cancellationToken).ConfigureAwait(false);
                var createdReturn = await _salesReturnRepo.AddAsync(new SalesReturn
                {
                    ReturnNo = returnNo,
                    RequestKey = requestKey,
                    RequestHash = requestHash,
                    SaleId = sale.Id,
                    CustomerId = sale.CustomerId,
                    ReturnDate = returnDate,
                    TotalAmount = totalReturnAmount,
                    Reason = reason,
                    Status = "Completed",
                    CreatedByUserId = returnRequest.CreatedByUserId
                }, cancellationToken).ConfigureAwait(false);

                foreach (var line in processedLines)
                {
                    var lineReason = string.IsNullOrWhiteSpace(line.Reason) ? reason : line.Reason.Trim();
                    await _salesReturnDetailRepo.AddAsync(new SalesReturnDetail
                    {
                        SalesReturnId = createdReturn.Id,
                        SaleDetailId = line.Original.Id,
                        ProductId = line.Original.ProductId,
                        Quantity = line.Quantity,
                        UnitPrice = line.Original.UnitPrice,
                        LineTotal = line.LineTotal,
                        Reason = lineReason
                    }, cancellationToken).ConfigureAwait(false);

                    if (!await _productRepo.TryIncrementStockAsync(
                            line.Original.ProductId, line.Quantity, returnRequest.CreatedByUserId ?? 0,
                            $"Return {returnNo}: {lineReason}", cancellationToken).ConfigureAwait(false))
                        throw new ValidationException($"Failed to restore stock for product {line.Original.ProductId}.");

                    await _stockMovementService.AddReturnMovementAsync(
                        returnId: createdReturn.Id,
                        productId: line.Original.ProductId,
                        quantity: line.Quantity,
                        unitCost: line.Original.UnitPrice,
                        locationId: sale.LocationId,
                        createdByUserId: returnRequest.CreatedByUserId,
                        reason: lineReason,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                decimal customerReceivableCredit = 0m;
                if (sale.CustomerId.GetValueOrDefault() > 0 && totalReturnAmount > 0m)
                {
                    var customerRows = await _outstandingService.GetCustomerOutstandingAsync(sale.CustomerId!.Value, cancellationToken).ConfigureAwait(false);
                    var saleRows = customerRows.Where(row => row.SaleId == sale.Id).ToList();
                    var openReceivable = saleRows
                        .Where(row => row.Balance > 0m && string.Equals(row.Status, "Open", StringComparison.OrdinalIgnoreCase))
                        .Sum(row => row.Balance);
                    var priorUnappliedCredit = saleRows
                        .Where(row => row.Balance < 0m
                            && (string.Equals(row.Status, "Open", StringComparison.OrdinalIgnoreCase)
                                || string.Equals(row.Status, "Credit", StringComparison.OrdinalIgnoreCase)))
                        .Sum(row => Math.Abs(row.Balance));
                    var remainingReceivable = Math.Max(0m, openReceivable - priorUnappliedCredit);
                    customerReceivableCredit = Math.Min(totalReturnAmount, remainingReceivable);

                    if (customerReceivableCredit > 0m)
                    {
                        var remainingCredit = customerReceivableCredit;
                        foreach (var outstanding in saleRows
                                     .Where(row => row.Balance > 0m && string.Equals(row.Status, "Open", StringComparison.OrdinalIgnoreCase))
                                     .OrderBy(row => row.TransactionDate)
                                     .ThenBy(row => row.Id))
                        {
                            if (remainingCredit <= 0m) break;

                            var appliedCredit = Math.Min(remainingCredit, outstanding.Balance);
                            var previousOutstanding = new
                            {
                                outstanding.DebitAmount,
                                outstanding.CreditAmount,
                                outstanding.Balance,
                                outstanding.Status,
                                outstanding.Description
                            };
                            outstanding.CreditAmount += appliedCredit;
                            outstanding.Balance -= appliedCredit;
                            if (outstanding.Balance <= 0m)
                            {
                                outstanding.Balance = 0m;
                                outstanding.Status = "Cleared";
                            }
                            outstanding.Description = $"{outstanding.Description} | Return {returnNo} credit applied: {appliedCredit:C2}";

                            await _outstandingService.UpdateCustomerOutstandingAsync(outstanding, cancellationToken).ConfigureAwait(false);
                            await _auditService.LogRequiredAsync(
                                entityName: nameof(CustomerOutstanding),
                                entityId: outstanding.Id,
                                action: "ReturnCredit",
                                oldValues: previousOutstanding,
                                newValues: new
                                {
                                    outstanding.DebitAmount,
                                    outstanding.CreditAmount,
                                    outstanding.Balance,
                                    outstanding.Status,
                                    SaleId = sale.Id,
                                    ReturnId = createdReturn.Id,
                                    AppliedCredit = appliedCredit
                                },
                                userId: returnRequest.CreatedByUserId,
                                userName: null,
                                description: $"Applied return {returnNo} credit of {appliedCredit:C2} to sale {sale.Id} receivable.",
                                cancellationToken: cancellationToken).ConfigureAwait(false);

                            remainingCredit -= appliedCredit;
                        }

                        if (remainingCredit > 0m)
                            throw new ValidationException("The sale receivable changed while processing the return; reconcile the customer account and retry.");
                    }
                }

                var paymentAmountToReverse = totalReturnAmount - customerReceivableCredit;
                if (paymentAmountToReverse > 0m)
                {
                    var linkedPayments = await _paymentService.GetBySaleAsync(sale.Id, cancellationToken).ConfigureAwait(false);
                    var settledPayments = linkedPayments.Where(IsSettledPayment).OrderBy(payment => payment.PaymentDate).ThenBy(payment => payment.Id).ToList();
                    var availablePaymentAmount = settledPayments.Sum(payment => GetRemainingReversibleAmount(sale.Id, payment, linkedPayments));
                    if (paymentAmountToReverse > availablePaymentAmount)
                        throw new ValidationException($"Return value exceeds the remaining receivable and unreversed posted payments by {paymentAmountToReverse - availablePaymentAmount:C2}; reconcile the sale ledger before returning.");

                    var remainingToReverse = paymentAmountToReverse;
                    foreach (var payment in settledPayments)
                    {
                        var availableForPayment = GetRemainingReversibleAmount(sale.Id, payment, linkedPayments);
                        var reversalAmount = Math.Min(remainingToReverse, availableForPayment);
                        if (reversalAmount <= 0m) continue;

                        var reversal = await _paymentRepository.AddAsync(new Payment
                        {
                            PaymentNo = GetReturnReversalPaymentNo(createdReturn.Id, payment.Id),
                            PaymentType = payment.PaymentType,
                            CustomerId = payment.CustomerId ?? sale.CustomerId,
                            SaleId = sale.Id,
                            PaymentDate = returnDate,
                            Amount = -reversalAmount,
                            Method = refundMethod ?? payment.Method,
                            ReferenceNo = payment.PaymentNo,
                            Status = "Reversed",
                            Notes = $"Ledger-only reversal linked to original payment {payment.PaymentNo}; no external refund was initiated.",
                            Description = $"Return {returnNo} reversal for sale #{sale.Id}"
                        }, cancellationToken).ConfigureAwait(false);
                        await _auditService.LogRequiredAsync(
                            entityName: nameof(Payment),
                            entityId: reversal.Id,
                            action: "Reverse",
                            oldValues: new { payment.Id, payment.PaymentNo, payment.SaleId, payment.Amount, payment.Method, payment.Status },
                            newValues: new
                            {
                                reversal.Id,
                                reversal.PaymentNo,
                                reversal.SaleId,
                                reversal.Amount,
                                reversal.Method,
                                reversal.Status,
                                OriginalPaymentId = payment.Id,
                                OriginalPaymentNo = payment.PaymentNo,
                                ReturnId = createdReturn.Id,
                                ExternalRefundInitiated = false
                            },
                            userId: returnRequest.CreatedByUserId,
                            userName: null,
                            description: $"Ledger-only return reversal of {payment.PaymentNo}; no external refund was initiated.",
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                        remainingToReverse -= reversalAmount;
                        if (remainingToReverse == 0m) break;
                    }
                }

                var returnedQuantities = previousReturnDetails
                    .GroupBy(detail => detail.SaleDetailId)
                    .ToDictionary(group => group.Key, group => group.Sum(detail => detail.Quantity));
                foreach (var line in processedLines)
                    returnedQuantities[line.Original.Id] = returnedQuantities.GetValueOrDefault(line.Original.Id) + line.Quantity;
                var finalSaleStatus = saleDetails.All(detail => returnedQuantities.GetValueOrDefault(detail.Id) >= detail.Quantity)
                    ? "Returned"
                    : "PartiallyReturned";

                var invoicesForSale = await _invoiceService.GetBySaleIdAsync(sale.Id, cancellationToken).ConfigureAwait(false)
                    ?? Array.Empty<Invoice>();
                var remainingInvoiceCredit = customerReceivableCredit;
                foreach (var invoice in invoicesForSale.OrderBy(invoice => invoice.InvoiceDate).ThenBy(invoice => invoice.Id))
                {
                    var previousInvoiceAmountDue = invoice.AmountDue;
                    var previousInvoiceStatus = invoice.Status;
                    var invoiceCredit = Math.Min(remainingInvoiceCredit, Math.Max(0m, invoice.AmountDue));
                    invoice.AmountDue = Math.Max(0m, invoice.AmountDue - invoiceCredit);
                    remainingInvoiceCredit -= invoiceCredit;
                    if (finalSaleStatus == "Returned")
                        invoice.Status = "Returned";
                    else if (invoice.AmountDue == 0m && string.Equals(invoice.Status, "Active", StringComparison.OrdinalIgnoreCase))
                        invoice.Status = "Paid";

                    if (invoice.AmountDue != previousInvoiceAmountDue || !string.Equals(invoice.Status, previousInvoiceStatus, StringComparison.OrdinalIgnoreCase))
                    {
                        await _invoiceService.UpdateAsync(invoice, cancellationToken).ConfigureAwait(false);
                        await _auditService.LogRequiredAsync(
                            entityName: nameof(Invoice),
                            entityId: invoice.Id,
                            action: "ReturnReconcile",
                            oldValues: new { AmountDue = previousInvoiceAmountDue, Status = previousInvoiceStatus },
                            newValues: new { invoice.AmountDue, invoice.Status, ReturnId = createdReturn.Id, AppliedReturnCredit = invoiceCredit },
                            userId: returnRequest.CreatedByUserId,
                            userName: null,
                            description: $"Invoice {invoice.InvoiceNo} reconciled with {invoiceCredit:C2} return credit {returnNo}; original invoice history retained.",
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }
                }

                if (invoicesForSale.Count > 0 && remainingInvoiceCredit > 0m)
                    throw new ValidationException("The sale's open receivable exceeds its invoice balances; reconcile the invoice ledger before processing this return.");

                if (!await _saleRepo.TryTransitionStatusAsync(sale.Id, "ReturnProcessing", finalSaleStatus, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException($"Could not finalize return status for sale {sale.Id}; the transaction will be rolled back.");

                await _auditService.LogRequiredAsync(
                    entityName: nameof(SalesReturn),
                    entityId: createdReturn.Id,
                    action: "Process",
                    oldValues: null,
                    newValues: new
                    {
                        createdReturn.Id,
                        createdReturn.ReturnNo,
                        createdReturn.SaleId,
                        createdReturn.CustomerId,
                        createdReturn.TotalAmount,
                        LineCount = processedLines.Count,
                        SaleStatus = finalSaleStatus,
                        CustomerReceivableCredit = customerReceivableCredit,
                        PaymentLedgerReversalAmount = paymentAmountToReverse,
                        ExternalRefundInitiated = false
                    },
                    userId: returnRequest.CreatedByUserId,
                    userName: null,
                    description: $"Return {returnNo} posted for {totalReturnAmount:C2}; AR credit and payment reversals are ledger entries only; no external refund was initiated.",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return createdReturn;
            }
            catch (Exception failure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["RollbackFailure"] = rollbackFailure;
                }

                throw;
            }
        }

        /// <inheritdoc />
        public async Task<Sale> VoidSaleAsync(int saleId, string reason, CancellationToken cancellationToken = default)
        {
            if (saleId <= 0)
                throw new ArgumentOutOfRangeException(nameof(saleId), saleId, "Sale ID must be positive.");
            if (string.IsNullOrWhiteSpace(reason))
                throw new ArgumentException("Void reason is required.", nameof(reason));

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                // Take the per-sale lock before any consistent reads. Payment posting
                // takes this same lock, serializing ledger changes and avoiding a stale
                // repeatable-read snapshot of linked payments.
                var sale = await _saleRepo.GetByIdForUpdateAsync(saleId, cancellationToken).ConfigureAwait(false);
                if (sale == null)
                    throw new ValidationException($"Sale {saleId} not found.");

                if (string.Equals(sale.Status, "Voided", StringComparison.OrdinalIgnoreCase))
                    throw new ValidationException($"Sale {saleId} is already voided.");

                if (string.Equals(sale.Status, "Returned", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(sale.Status, "PartiallyReturned", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ValidationException($"Cannot void a {sale.Status?.ToLowerInvariant() ?? "returned"} sale. Process a return reversal instead.");
                }

                var priorReturnDetails = await _salesReturnDetailRepo.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false)
                    ?? Array.Empty<SalesReturnDetail>();
                if (priorReturnDetails.Count > 0)
                    throw new ValidationException($"Sale {saleId} has existing return details and cannot be voided without risking duplicate stock restoration. Continue with a return instead.");
                var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false);

                var previousSaleStatus = sale.Status;
                var transitioned = await _saleRepo.TryTransitionStatusAsync(
                    saleId, previousSaleStatus, "Voided", cancellationToken).ConfigureAwait(false);
                if (!transitioned)
                {
                    throw new ValidationException(
                        $"Sale {saleId} changed while it was being voided. Reload the sale and try again.");
                }
                sale.Status = "Voided";

                // Preserve original receipts and append a negative local-ledger row for
                // each still-unreversed, cleared payment. No external payment rail is called.
                var linkedPayments = await _paymentService.GetBySaleAsync(saleId, cancellationToken).ConfigureAwait(false);
                var settledPayments = linkedPayments.Where(IsSettledPayment).ToList();
                var amountPreviouslyPaid = settledPayments.Sum(payment => payment.Amount);
                var unpaidAmount = Math.Max(0m, sale.TotalAmount - amountPreviouslyPaid);
                decimal totalReversed = 0m;

                foreach (var payment in settledPayments)
                {
                    var reversalPaymentNo = GetReversalPaymentNo(saleId, payment.Id);
                    var alreadyReversed = linkedPayments
                        .Where(candidate => string.Equals(candidate.Status, "Reversed", StringComparison.OrdinalIgnoreCase)
                            && candidate.Amount < 0m
                            && (string.Equals(candidate.ReferenceNo, payment.PaymentNo, StringComparison.OrdinalIgnoreCase)
                                || string.Equals(candidate.PaymentNo, reversalPaymentNo, StringComparison.OrdinalIgnoreCase)))
                        .Sum(candidate => Math.Abs(candidate.Amount));
                    var reversalAmount = Math.Min(payment.Amount, Math.Max(0m, payment.Amount - alreadyReversed));
                    if (reversalAmount <= 0m)
                        continue;

                    var reversal = new Payment
                    {
                        PaymentNo = reversalPaymentNo,
                        PaymentType = payment.PaymentType,
                        CustomerId = payment.CustomerId,
                        SaleId = saleId,
                        PaymentDate = DateTime.UtcNow,
                        Amount = -reversalAmount,
                        Method = payment.Method,
                        ReferenceNo = payment.PaymentNo,
                        Status = "Reversed",
                        Notes = $"Ledger reversal only; original payment {payment.PaymentNo}. No external refund was initiated.",
                        Description = $"Void reversal for sale #{saleId}: {reason}"
                    };
                    var savedReversal = await _paymentRepository.AddAsync(reversal, cancellationToken).ConfigureAwait(false);
                    totalReversed += reversalAmount;

                    await _auditService.LogRequiredAsync(
                        entityName: nameof(Payment),
                        entityId: savedReversal.Id,
                        action: "Reverse",
                        oldValues: new { payment.Id, payment.PaymentNo, payment.SaleId, payment.Amount, payment.Method, payment.Status },
                        newValues: new
                        {
                            savedReversal.Id,
                            savedReversal.PaymentNo,
                            savedReversal.SaleId,
                            savedReversal.Amount,
                            savedReversal.Method,
                            savedReversal.Status,
                            OriginalPaymentId = payment.Id,
                            ExternalRefundInitiated = false
                        },
                        userId: null,
                        userName: null,
                        description: $"Ledger-only reversal of {payment.PaymentNo} for sale #{saleId}; no external refund was initiated.",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                // Reconcile only the sale's actual open AR, never the paid portion.
                // The balance must match the posted-payment calculation before we close
                // it; a mismatch is safer to stop and reconcile than to create credit.
                decimal outstandingCreditApplied = 0m;
                if (sale.CustomerId.GetValueOrDefault() > 0)
                {
                    var customerOutstanding = await _outstandingService.GetCustomerOutstandingAsync(
                        sale.CustomerId.GetValueOrDefault(), cancellationToken).ConfigureAwait(false);
                    var openSaleBalances = customerOutstanding
                        .Where(outstanding => outstanding.SaleId == saleId
                            && string.Equals(outstanding.Status, "Open", StringComparison.OrdinalIgnoreCase)
                            && outstanding.Balance > 0m)
                        .OrderBy(outstanding => outstanding.TransactionDate)
                        .ToList();
                    var openBalance = openSaleBalances.Sum(outstanding => outstanding.Balance);
                    if (openBalance != unpaidAmount)
                    {
                        throw new ValidationException(
                            $"Sale {saleId} outstanding balance ({openBalance:C2}) does not match its posted-payment balance ({unpaidAmount:C2}). Reconcile the customer account before voiding.");
                    }

                    foreach (var outstanding in openSaleBalances)
                    {
                        var previousOutstanding = new
                        {
                            outstanding.CreditAmount,
                            outstanding.Balance,
                            outstanding.Status,
                            outstanding.Description
                        };
                        var appliedCredit = outstanding.Balance;
                        outstanding.CreditAmount += appliedCredit;
                        outstanding.Balance = 0m;
                        outstanding.Status = "Cleared";
                        outstanding.Description = $"{outstanding.Description} | Void credit applied: {appliedCredit:C2} ({reason})";
                        await _outstandingService.UpdateCustomerOutstandingAsync(outstanding, cancellationToken).ConfigureAwait(false);
                        outstandingCreditApplied += appliedCredit;

                        await _auditService.LogRequiredAsync(
                            entityName: nameof(CustomerOutstanding),
                            entityId: outstanding.Id,
                            action: "VoidCredit",
                            oldValues: previousOutstanding,
                            newValues: new
                            {
                                outstanding.CreditAmount,
                                outstanding.Balance,
                                outstanding.Status,
                                SaleId = saleId,
                                AppliedCredit = appliedCredit
                            },
                            userId: null,
                            userName: null,
                            description: $"Applied {appliedCredit:C2} void credit to close sale #{saleId} receivable.",
                            cancellationToken: cancellationToken).ConfigureAwait(false);
                    }
                }

                // A fully paid invoice is still voided; the historical invoice/payment
                // rows remain available for audit and report reconciliation.
                var invoices = await _invoiceService.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false);
                foreach (var invoice in invoices)
                {
                    if (string.Equals(invoice.Status, "Voided", StringComparison.OrdinalIgnoreCase))
                        continue;

                    var previousInvoiceStatus = invoice.Status;
                    invoice.Status = "Voided";
                    await _invoiceService.UpdateAsync(invoice, cancellationToken).ConfigureAwait(false);
                    await _auditService.LogRequiredAsync(
                        entityName: nameof(Invoice),
                        entityId: invoice.Id,
                        action: "Void",
                        oldValues: new { Status = previousInvoiceStatus, invoice.AmountDue },
                        newValues: new { Status = "Voided", invoice.AmountDue, SaleId = saleId },
                        userId: null,
                        userName: null,
                        description: $"Invoice {invoice.InvoiceNo} voided with sale #{saleId}.",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                foreach (var detail in saleDetails)
                {
                    var incrementSuccess = await _productRepo.TryIncrementStockAsync(
                        detail.ProductId,
                        detail.Quantity,
                        0,
                        $"Void sale #{saleId}: {reason}",
                        cancellationToken).ConfigureAwait(false);
                    if (!incrementSuccess)
                        throw new ValidationException($"Failed to restore stock for product {detail.ProductId}. Product may not exist.");

                    await _stockMovementService.AddVoidMovementAsync(
                        saleId: saleId,
                        productId: detail.ProductId,
                        quantity: detail.Quantity,
                        unitCost: detail.UnitPrice,
                        locationId: sale.LocationId,
                        createdByUserId: 0,
                        reason: $"Void sale #{saleId}: {reason}",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                await _stockMovementService.AddVoidMovementAsync(
                    saleId: saleId,
                    productId: 0,
                    quantity: 0,
                    unitCost: 0,
                    locationId: sale.LocationId,
                    createdByUserId: 0,
                    reason: $"Void sale #{saleId}: {reason}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _auditService.LogRequiredAsync(
                    entityName: nameof(Sale),
                    entityId: sale.Id,
                    action: "Void",
                    oldValues: new { Status = previousSaleStatus },
                    newValues: new
                    {
                        Status = "Voided",
                        PaymentAmountReversed = totalReversed,
                        OutstandingCreditApplied = outstandingCreditApplied,
                        ExternalRefundInitiated = false
                    },
                    userId: null,
                    userName: null,
                    description: $"Sale #{sale.Id} voided: {reason}. Payment reversals are ledger-only; no external refund was initiated.",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return sale;
            }
            catch (Exception failure)
            {
                try
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception rollbackFailure)
                {
                    failure.Data["RollbackFailure"] = rollbackFailure;
                }
                throw;
            }
        }

        private static List<NormalizedSalesReturnLine> NormalizeReturnLines(List<SalesReturnLineRequest>? requestLines)
        {
            if (requestLines == null || requestLines.Count == 0)
                throw new ValidationException("A return must have at least one line item.");
            if (requestLines.Any(line => line == null || line.SaleDetailId <= 0 || line.Quantity <= 0))
                throw new ValidationException("Every return line must reference a sale detail and have a positive quantity.");

            return requestLines
                .GroupBy(line => line.SaleDetailId)
                .Select(group => new NormalizedSalesReturnLine(
                    group.Key,
                    group.Aggregate(0, (quantity, line) => checked(quantity + line.Quantity)),
                    string.Join("; ", group.Select(line => line.Reason?.Trim())
                        .Where(value => !string.IsNullOrWhiteSpace(value))
                        .Distinct(StringComparer.OrdinalIgnoreCase))))
                .OrderBy(line => line.SaleDetailId)
                .ToList();
        }

        private static string? NormalizeReturnRefundMethod(string? method)
        {
            if (string.IsNullOrWhiteSpace(method)) return null;
            var supported = new[] { "Cash", "Card", "Mobile", "Bank" }
                .FirstOrDefault(value => value.Equals(method.Trim(), StringComparison.OrdinalIgnoreCase));
            if (supported == null)
                throw new ValidationException("Store credit is not supported because this system has no store-credit wallet. Choose Cash, Card, Mobile, or Bank for the local ledger label.");
            return supported;
        }

        private static string ComputeReturnRequestHash(
            int saleId,
            IReadOnlyList<NormalizedSalesReturnLine> lines,
            string reason,
            string? refundMethod)
        {
            var canonical = JsonSerializer.Serialize(new
            {
                SaleId = saleId,
                Reason = reason,
                RefundMethod = refundMethod,
                Lines = lines.Select(line => new { line.SaleDetailId, line.Quantity, line.Reason })
            });
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        }

        private static string ComputeSaleRequestHash(Sale sale, IEnumerable<SaleDetail> lines, SalePaymentRequest? payment)
        {
            var canonical = JsonSerializer.Serialize(new
            {
                sale.CustomerId,
                sale.CustomerName,
                sale.SaleDate,
                sale.Status,
                sale.LocationId,
                PaymentIsExplicit = payment is not null,
                Payment = payment is null
                    ? null
                    : new
                    {
                        AmountTendered = Math.Round(payment.AmountTendered, 2, MidpointRounding.ToEven),
                        Method = payment.Method?.Trim().ToUpperInvariant(),
                        payment.ReferenceNo
                    },
                Lines = lines.Select(line => new
                {
                    line.ProductId,
                    line.Quantity,
                    UnitPrice = Math.Round(line.UnitPrice, 2, MidpointRounding.ToEven),
                    DiscountAmount = Math.Round(line.DiscountAmount, 2, MidpointRounding.ToEven),
                    TaxAmount = Math.Round(line.TaxAmount, 2, MidpointRounding.ToEven),
                    DiscountPercentage = Math.Round(line.DiscountPercentage, 4, MidpointRounding.ToEven),
                    ProductName = line.Product?.Name?.Trim()
                }).ToArray()
            });

            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
        }

        private static void EnsureSameSaleRequest(Sale existingSale, string requestHash)
        {
            if (!string.Equals(existingSale.RequestHash, requestHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new ValidationException("This sale request key has already been used with different sale contents.");
            }
        }

        private async Task<SaleCreationResult> CreateReplayResultAsync(Sale existingSale, CancellationToken cancellationToken)
        {
            if (!string.IsNullOrWhiteSpace(existingSale.ReceiptText))
            {
                return new SaleCreationResult(existingSale, existingSale.ReceiptText);
            }

            existingSale.SaleDetails = (await _saleDetailRepo.GetBySaleIdAsync(existingSale.Id, cancellationToken).ConfigureAwait(false)).ToList();
            var receiptText = await _salePrintService.GenerateSalePrintAsync(existingSale).ConfigureAwait(false);
            return new SaleCreationResult(existingSale, receiptText);
        }

        private static decimal GetOriginalSaleLineTotal(SaleDetail detail)
        {
            var amount = detail.LineTotal != 0m ? detail.LineTotal : detail.CalculateLineTotal();
            if (amount < 0m)
                throw new ValidationException($"Sale detail {detail.Id} has a negative original line total.");
            return Math.Round(amount, 2, MidpointRounding.ToEven);
        }

        private static bool IsReturnableSaleStatus(string? status) =>
            string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
            || string.Equals(status, "PartiallyReturned", StringComparison.OrdinalIgnoreCase);

        private static decimal GetRemainingReversibleAmount(int saleId, Payment payment, IReadOnlyList<Payment> linkedPayments)
        {
            var voidReversalNo = GetReversalPaymentNo(saleId, payment.Id);
            var alreadyReversed = linkedPayments
                .Where(candidate => candidate.Amount < 0m
                    && string.Equals(candidate.Status, "Reversed", StringComparison.OrdinalIgnoreCase)
                    && (string.Equals(candidate.ReferenceNo, payment.PaymentNo, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(candidate.PaymentNo, voidReversalNo, StringComparison.OrdinalIgnoreCase)))
                .Sum(candidate => Math.Abs(candidate.Amount));
            return Math.Max(0m, payment.Amount - alreadyReversed);
        }

        private static string GetReturnReversalPaymentNo(int returnId, int paymentId) =>
            $"REV-RT{returnId:D8}-P{paymentId:D8}";

        private sealed record NormalizedSalesReturnLine(int SaleDetailId, int Quantity, string? Reason);

        private static bool IsSettledPayment(Payment payment) =>
            payment.Amount > 0m
            && (string.Equals(payment.Status, "Cleared", StringComparison.OrdinalIgnoreCase)
                || string.Equals(payment.Status, "Completed", StringComparison.OrdinalIgnoreCase));

        private static string GetReversalPaymentNo(int saleId, int paymentId) =>
            $"REV-S{saleId:D8}-P{paymentId:D8}";
    }
}
