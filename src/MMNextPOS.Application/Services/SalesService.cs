using System;
using System.Collections.Generic;
using System.Linq;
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
        /// <summary>Fallback stock location for legacy sales that carry no LocationId.</summary>
        public const int DefaultStockLocationId = 1;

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
        private readonly ITaxRateService _taxRateService;
        private readonly ISalePrintService _salePrintService;
        private readonly ISyncOutboxService? _outbox;
        private readonly IProductLocationStockRepository? _locationStockRepo;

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
            ITaxRateService taxRateService, ISalePrintService salePrintService,
            ISyncOutboxService? outbox = null,
            IProductLocationStockRepository? locationStockRepo = null)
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
            _taxRateService = taxRateService ?? throw new ArgumentNullException(nameof(taxRateService));
            _salePrintService = salePrintService ?? throw new ArgumentNullException(nameof(salePrintService));
            // Optional so existing constructions/tests keep working; DI supplies it.
            // When present, sync events enqueue in the SAME transaction as the
            // business write (shared UnitOfWork connection), so an event can
            // never be lost or orphaned. See docs/OFFLINE-SYNC-DESIGN.md.
            _outbox = outbox;
            _locationStockRepo = locationStockRepo;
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

        public Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, CancellationToken cancellationToken = default)
        {
            return CreateSaleAsync(sale, details, null, cancellationToken);
        }

        public async Task<Sale> CreateSaleAsync(Sale sale, IEnumerable<SaleDetail> details, SalePaymentRequest? payment, CancellationToken cancellationToken = default)
        {
            if (sale == null) throw new ArgumentNullException(nameof(sale));
            if (details == null) throw new ArgumentNullException(nameof(details));

            var detailList = details as IList<SaleDetail> ?? details.ToList();
            if (detailList.Count == 0)
            {
                throw new ValidationException("A sale must have at least one line item.");
            }

            // Header-level adjustments are captured before the header is normalised.
            // Line-level discounts/taxes live on the details and are summed below.
            var headerDiscount = sale.DiscountAmount;
            var headerTax = sale.TaxAmount;
            if (headerDiscount < 0m) throw new ValidationException("Sale discount amount must be non-negative.");
            if (headerTax < 0m) throw new ValidationException("Sale tax amount must be non-negative.");

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                // 1) Aggregate duplicate lines (same ProductId → sum Quantity, last UnitPrice wins).
                var aggregated = AggregateDuplicateLines(detailList);

                // 2) Apply tax rates based on customer type/jurisdiction if not explicitly set.
                //    Only applies when TaxAmount is 0 (not explicitly provided by scanner/override).
                if (sale.CustomerId > 0)
                {
                    var taxRate = await _taxRateService.GetTaxRateForCustomerAsync(sale.CustomerId, cancellationToken).ConfigureAwait(false);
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

                // 3) Round money per line (banker's half-even) and derive the header money breakdown.
                //    All pure validation happens BEFORE stock is touched, so invalid money input
                //    fails without a database round-trip.
                var rounded = RoundLines(aggregated);

                var lineSubTotal = rounded.Sum(l => Math.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.ToEven));
                var lineDiscount = rounded.Sum(l => l.DiscountAmount);
                var lineTax = rounded.Sum(l => l.TaxAmount);
                var lineNet = rounded.Sum(l => l.LineTotal);

                if (headerDiscount > lineNet)
                {
                    throw new ValidationException(
                        $"Sale discount amount ({headerDiscount:C2}) cannot exceed the sale net amount ({lineNet:C2}).");
                }

                var netAmount = Math.Round(lineNet - headerDiscount + headerTax, 2, MidpointRounding.ToEven);
                if (netAmount < 0m)
                {
                    throw new ValidationException("Sale net amount cannot be negative.");
                }

                // 4) Payment allocation. Only the amount actually applied to this sale is
                //    revenue; any excess is change. The unpaid remainder is the receivable.
                var tendered = payment?.AmountTendered ?? sale.PaidAmount;
                if (tendered < 0m)
                {
                    throw new ValidationException("Tendered amount must be non-negative.");
                }

                var appliedAmount = Math.Min(tendered, netAmount);
                var changeAmount = Math.Max(0m, tendered - netAmount);
                var unpaidAmount = Math.Round(netAmount - appliedAmount, 2, MidpointRounding.ToEven);

                sale.SubTotal = Math.Round(lineSubTotal, 2, MidpointRounding.ToEven);
                sale.DiscountAmount = Math.Round(lineDiscount + headerDiscount, 2, MidpointRounding.ToEven);
                sale.TaxAmount = Math.Round(lineTax + headerTax, 2, MidpointRounding.ToEven);
                sale.NetAmount = netAmount;
                // TotalAmount is the legacy column name and is kept as an exact alias of NetAmount
                // so existing queries, reports, and tests remain correct.
                sale.TotalAmount = netAmount;
                sale.PaidAmount = appliedAmount;
                sale.ChangeAmount = changeAmount;
                sale.PaymentMethod = payment?.Method
                    ?? sale.PaymentMethod
                    ?? (appliedAmount > 0m ? "Cash" : "Credit");

                // 5) Atomic stock reservation per line. InsufficientStockException
                //    on any line rolls the whole transaction back; no later lines run.
                //    Stock comes from the sale's own location (multi-branch/SaaS);
                //    legacy sales without a location fall back to the default location 1.
                var stockLocationId = sale.LocationId ?? DefaultStockLocationId;
                if (stockLocationId <= 0)
                {
                    throw new ValidationException("Sale location must be a positive location id.");
                }
                foreach (var d in aggregated)
                {
                    // Per-location balance first when tracked there; a
                    // shortfall at this branch blocks the sale even if
                    // another branch holds stock. Untracked locations
                    // fall through to the global total as before.
                    var locationOk = await LocationStockHelper.TryAdjustOutboundAsync(
                        _locationStockRepo, d.ProductId, stockLocationId, d.Quantity, cancellationToken)
                        .ConfigureAwait(false);
                    if (!locationOk)
                    {
                        var p = await _productRepo.GetByIdAsync(d.ProductId, cancellationToken).ConfigureAwait(false);
                        throw new InsufficientStockException(
                            $"Insufficient stock at location {stockLocationId} for product {p?.Name ?? d.ProductId.ToString()}.");
                    }
                    var ok = await _productRepo.TryDecrementStockAsync(d.ProductId, d.Quantity, 0, "Sale", cancellationToken).ConfigureAwait(false);
                    if (!ok)
                    {
                        var p = await _productRepo.GetByIdAsync(d.ProductId, cancellationToken).ConfigureAwait(false);
                        if (p == null)
                        {
                            throw new ValidationException($"Product {d.ProductId} not found.");
                        }
                        throw new InsufficientStockException($"Insufficient stock for product {p.Name}.");
                    }
                }

                if (sale.SaleDate == default)
                {
                    sale.SaleDate = DateTime.UtcNow;
                }
                if (string.IsNullOrWhiteSpace(sale.Status))
                {
                    sale.Status = "Completed";
                }

                // 6) Persist sale header + details.
                var createdSale = await _saleRepo.CreateSaleWithDetailsAsync(sale, rounded, cancellationToken).ConfigureAwait(false);

                // 7) Stock movement header + one detail per sale line.
                var saleMovement = await _stockMovementService.AddSaleMovementAsync(createdSale, (IReadOnlyList<SaleDetail>)rounded, createdByUserId: null, cancellationToken).ConfigureAwait(false);

                // 8) Auto-generated invoice number + Invoice row, linked back to the sale.
                //    AmountDue is only the unpaid portion; a paid cash sale has zero due.
                var invoiceNo = await _invoiceNumberGenerator.NextAsync("INV", cancellationToken).ConfigureAwait(false);
                var invoice = new Invoice
                {
                    InvoiceNo = invoiceNo,
                    SaleId = createdSale.Id,
                    CustomerId = createdSale.CustomerId,
                    InvoiceDate = createdSale.SaleDate,
                    AmountDue = unpaidAmount,
                    Status = unpaidAmount > 0m ? "Active" : "Paid"
                };
                await _invoiceService.AddAsync(invoice, cancellationToken).ConfigureAwait(false);
                // The Sale entity does not currently carry InvoiceId; the link is
                // preserved via the Invoice row's SaleId FK. Tests verify the
                // Invoice.SaleId, not a back-reference on Sale.

                // 9) Customer outstanding for the UNPAID portion only. A fully paid
                //    cash sale must leave zero open receivable (audit finding F-01).
                if (createdSale.CustomerId > 0 && unpaidAmount > 0m)
                {
                    var open = new CustomerOutstanding
                    {
                        CustomerId = createdSale.CustomerId,
                        SaleId = createdSale.Id,
                        TransactionDate = createdSale.SaleDate,
                        DebitAmount = unpaidAmount,
                        CreditAmount = 0m,
                        Balance = unpaidAmount,
                        Description = $"Auto from sale {createdSale.Id} / invoice {invoiceNo} (unpaid {unpaidAmount:C2})",
                        Status = "Open"
                    };
                    await _outstandingService.AddCustomerOutstandingAsync(open, cancellationToken).ConfigureAwait(false);
                }

                // 10) Audit INSIDE the transaction. A failure here rolls back the sale,
                //     so the audit row and the business write are atomic.
                await _auditService.LogAsync(
                    entityName: nameof(Sale),
                    entityId: createdSale.Id,
                    action: "Create",
                    oldValues: null,
                    newValues: new
                    {
                        SaleId = createdSale.Id,
                        InvoiceNo = invoiceNo,
                        CustomerId = createdSale.CustomerId,
                        SubTotal = createdSale.SubTotal,
                        DiscountAmount = createdSale.DiscountAmount,
                        TaxAmount = createdSale.TaxAmount,
                        NetAmount = createdSale.NetAmount,
                        PaidAmount = createdSale.PaidAmount,
                        ChangeAmount = createdSale.ChangeAmount,
                        PaymentMethod = createdSale.PaymentMethod,
                        UnpaidAmount = unpaidAmount,
                        LineCount = rounded.Count
                    },
                    userId: null,
                    userName: null,
                    description: $"Sale {invoiceNo} posted: {rounded.Count} lines, net {createdSale.NetAmount:C2}, paid {createdSale.PaidAmount:C2}, unpaid {unpaidAmount:C2}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // Generate print output for the completed sale
                var printOutput = await _salePrintService.GenerateSalePrintAsync(createdSale).ConfigureAwait(false);
                // Optionally log or store print output here if needed for later retrieval

                // 11) Payment record for the applied amount only (never the tendered excess).
                if (appliedAmount > 0m && createdSale.CustomerId > 0)
                {
                    var paymentRecord = new Payment
                    {
                        PaymentNo = $"PAY-{invoiceNo}",
                        PaymentType = "Customer",
                        SaleId = createdSale.Id,
                        CustomerId = createdSale.CustomerId,
                        Amount = appliedAmount,
                        Method = createdSale.PaymentMethod ?? "Cash",
                        ReferenceNo = payment?.ReferenceNo,
                        PaymentDate = createdSale.SaleDate,
                        Status = "Completed",
                        Notes = payment?.Notes,
                        Description = $"Payment for sale {invoiceNo}"
                    };
                    await _paymentService.AddAsync(paymentRecord, cancellationToken).ConfigureAwait(false);
                }

                // Offline-sync outbox, INSIDE the transaction: sale + stock
                // movement events commit or roll back with the sale itself.
                if (_outbox != null)
                {
                    await _outbox.EnqueueSaleAsync(createdSale, cancellationToken).ConfigureAwait(false);
                    await _outbox.EnqueueStockMovementAsync(saleMovement, cancellationToken).ConfigureAwait(false);
                }

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return createdSale;
            }
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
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

        /// <summary>
        /// Combines repeated lines for the same product at the same unit
        /// price into one line; quantities, discounts, and taxes are summed.
        /// Lines at different prices stay separate so aggregation can never
        /// change the money total (QA 2026-12, finding C4).
        /// Throws if any line has a non-positive quantity.
        /// </summary>
        public static IList<SaleDetail> AggregateDuplicateLines(IList<SaleDetail> input)
        {
            var byProduct = new Dictionary<(int ProductId, decimal UnitPrice), SaleDetail>();
            var order = new List<(int ProductId, decimal UnitPrice)>();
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
                var key = (d.ProductId, d.UnitPrice);
                if (byProduct.TryGetValue(key, out var existing))
                {
                    existing.Quantity += d.Quantity;
                    existing.DiscountAmount += d.DiscountAmount;
                    existing.TaxAmount += d.TaxAmount;
                }
                else
                {
                    byProduct[key] = new SaleDetail
                    {
                        ProductId = d.ProductId,
                        Quantity = d.Quantity,
                        UnitPrice = d.UnitPrice,
                        DiscountAmount = d.DiscountAmount,
                        TaxAmount = d.TaxAmount
                    };
                    order.Add(key);
                }
            }
            return order.Select(key => byProduct[key]).ToList();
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
            if (returnRequest.Lines == null || returnRequest.Lines.Count == 0)
            {
                throw new ValidationException("A return must have at least one line item.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                // 1) Validate the original sale exists and is in a returnable state
                var sale = await _saleRepo.GetByIdAsync(returnRequest.SaleId, cancellationToken).ConfigureAwait(false);
                if (sale == null)
                {
                    throw new ValidationException($"Sale {returnRequest.SaleId} not found.");
                }

                if (sale.Status == "Voided" || sale.Status == "Returned")
                {
                    throw new ValidationException($"Cannot return a {sale.Status?.ToLower() ?? "unknown"} sale.");
                }

                // The refund/credit must go to the customer who bought, never
                // to a caller-supplied different customer (QA C3).
                if (returnRequest.CustomerId > 0 && sale.CustomerId > 0
                    && returnRequest.CustomerId != sale.CustomerId)
                {
                    throw new ValidationException(
                        "Return customer does not match the original sale customer.");
                }

                // 2) Get the original sale details for validation
                var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(returnRequest.SaleId, cancellationToken).ConfigureAwait(false);

                // 3) Aggregate duplicate return lines for the same sale detail
                //    BEFORE validating quantities, so splitting one return into
                //    several lines cannot bypass the available-to-return cap.
                var aggregatedLines = returnRequest.Lines
                    .GroupBy(l => l.SaleDetailId)
                    .Select(g => new
                    {
                        SaleDetailId = g.Key,
                        ProductIds = g.Select(l => l.ProductId).Distinct().ToList(),
                        Quantity = g.Sum(l => l.Quantity),
                        HasNonPositiveLine = g.Any(l => l.Quantity <= 0),
                        Reason = g.Select(l => l.Reason).FirstOrDefault(r => !string.IsNullOrWhiteSpace(r))
                    })
                    .ToList();

                // 4) Validate each aggregated line against the original sale.
                //    The refund price always comes from the original sale line;
                //    any caller-supplied UnitPrice is ignored.
                var lineTotalsSum = saleDetails.Sum(d => d.CalculateLineTotal());
                var effectiveNet = sale.NetAmount > 0m ? sale.NetAmount : sale.TotalAmount;
                var headerFactor = lineTotalsSum > 0m && effectiveNet > 0m
                    ? effectiveNet / lineTotalsSum
                    : 1m;

                var validatedLines = new List<(SaleDetail Original, int Quantity, decimal RefundAmount, string? Reason)>();
                foreach (var returnLine in aggregatedLines)
                {
                    var originalDetail = saleDetails.FirstOrDefault(d => d.Id == returnLine.SaleDetailId);
                    if (originalDetail == null)
                    {
                        throw new ValidationException($"Sale detail {returnLine.SaleDetailId} not found in the original sale.");
                    }

                    if (returnLine.HasNonPositiveLine || returnLine.Quantity <= 0)
                    {
                        throw new ValidationException($"Return quantity must be positive for product {originalDetail.ProductId}.");
                    }

                    if (returnLine.ProductIds.Any(pid => pid != originalDetail.ProductId))
                    {
                        throw new ValidationException(
                            $"Return product does not match the original sale detail {returnLine.SaleDetailId}.");
                    }

                    // Check if we're not returning more than was sold (accounting for previous returns)
                    var alreadyReturned = await _salesReturnDetailRepo.GetBySaleDetailIdAsync(returnLine.SaleDetailId, cancellationToken);
                    var totalReturnedQty = alreadyReturned.Sum(r => r.Quantity);
                    var availableToReturn = originalDetail.Quantity - totalReturnedQty;

                    if (returnLine.Quantity > availableToReturn)
                    {
                        throw new ValidationException($"Cannot return {returnLine.Quantity} units. Only {availableToReturn} units available for return.");
                    }

                    // Prorate the original line total (which already includes the
                    // line discount and tax) by the returned fraction, then apply
                    // the header-level factor (net / sum of line totals) so a
                    // header discount/tax is shared too: a full return can never
                    // refund more than the sale net (QA C3).
                    var originalLineTotal = originalDetail.CalculateLineTotal();
                    var refundAmount = Math.Round(
                        originalLineTotal * returnLine.Quantity / originalDetail.Quantity * headerFactor,
                        2, MidpointRounding.ToEven);

                    validatedLines.Add((originalDetail, returnLine.Quantity, refundAmount, returnLine.Reason));
                }

                // 5) Generate return number
                var returnNo = await _returnNumberGenerator.NextAsync("RET", CancellationToken.None).ConfigureAwait(false);

                // 6) Create the sales return header
                var salesReturn = new SalesReturn
                {
                    ReturnNo = returnRequest.ReturnNo ?? returnNo,
                    SaleId = returnRequest.SaleId,
                    CustomerId = returnRequest.CustomerId,
                    ReturnDate = DateTime.UtcNow,
                    TotalAmount = 0m, // Will be calculated
                    Reason = returnRequest.Reason ?? "Customer return",
                    Status = "Active",
                    CreatedByUserId = returnRequest.CreatedByUserId
                };

                var createdReturn = await _salesReturnRepo.AddAsync(salesReturn, cancellationToken).ConfigureAwait(false);

                // 7) Process each aggregated return line
                decimal totalReturnAmount = 0m;

                foreach (var (originalDetail, quantity, refundAmount, reason) in validatedLines)
                {
                    // Create return detail at the original sale price
                    var returnDetail = new SalesReturnDetail
                    {
                        SalesReturnId = createdReturn.Id,
                        SaleDetailId = originalDetail.Id,
                        ProductId = originalDetail.ProductId,
                        Quantity = quantity,
                        UnitPrice = originalDetail.UnitPrice,
                        Reason = reason
                    };

                    await _salesReturnDetailRepo.AddAsync(returnDetail, cancellationToken).ConfigureAwait(false);

                    totalReturnAmount += refundAmount;

                    // Restore stock for the returned product
                    var incrementSuccess = await _productRepo.TryIncrementStockAsync(
                        originalDetail.ProductId,
                        quantity,
                        returnRequest.CreatedByUserId ?? 0,
                        reason ?? returnRequest.Reason ?? "Customer return",
                        cancellationToken).ConfigureAwait(false);

                    if (!incrementSuccess)
                    {
                        throw new ValidationException($"Failed to restore stock for product {originalDetail.ProductId}. Product may not exist.");
                    }

                    // Create stock movement for the return
                    var returnMovement = await _stockMovementService.AddReturnMovementAsync(
                        returnId: createdReturn.Id,
                        productId: originalDetail.ProductId,
                        quantity: quantity,
                        unitCost: originalDetail.UnitPrice,
                        locationId: sale.LocationId,
                        createdByUserId: returnRequest.CreatedByUserId,
                        reason: reason ?? returnRequest.Reason ?? "Customer return",
                        cancellationToken: cancellationToken).ConfigureAwait(false);

                    if (_outbox != null)
                        await _outbox.EnqueueStockMovementAsync(returnMovement, cancellationToken).ConfigureAwait(false);
                }

                // 7) Update the return header with total amount
                salesReturn.TotalAmount = totalReturnAmount;
                await _salesReturnRepo.UpdateAsync(salesReturn, cancellationToken).ConfigureAwait(false);

                // 7b) Mark the sale Returned / PartiallyReturned so it can no
                // longer be voided (double stock restore) and reports stop
                // counting it as a plain completed sale (QA C1).
                var returnedByDetail = new Dictionary<int, int>();
                foreach (var detail in saleDetails)
                {
                    var prior = await _salesReturnDetailRepo
                        .GetBySaleDetailIdAsync(detail.Id, cancellationToken).ConfigureAwait(false);
                    returnedByDetail[detail.Id] = prior.Sum(r => r.Quantity);
                }
                var allReturned = saleDetails.All(d =>
                    returnedByDetail.TryGetValue(d.Id, out var q) && q >= d.Quantity);
                sale.Status = allReturned ? "Returned" : "PartiallyReturned";
                await _saleRepo.UpdateAsync(sale, cancellationToken).ConfigureAwait(false);

                // 8) Update customer outstanding (credit the customer)
                var creditCustomerId = sale.CustomerId > 0 ? sale.CustomerId : returnRequest.CustomerId;
                if (creditCustomerId > 0 && totalReturnAmount > 0m)
                {
                    var credit = new CustomerOutstanding
                    {
                        CustomerId = creditCustomerId,
                        SaleId = returnRequest.SaleId,
                        TransactionDate = DateTime.UtcNow,
                        DebitAmount = 0m,
                        CreditAmount = totalReturnAmount,
                        Balance = -totalReturnAmount, // Credit reduces balance
                        Description = $"Return {salesReturn.ReturnNo} for sale {returnRequest.SaleId}",
                        Status = "Open"
                    };
                    await _outstandingService.AddCustomerOutstandingAsync(credit, cancellationToken).ConfigureAwait(false);
                }

                // 9) Audit log
                await _auditService.LogAsync(
                    entityName: nameof(SalesReturn),
                    entityId: createdReturn.Id,
                    action: "Create",
                    oldValues: null,
                    newValues: new
                    {
                        ReturnId = createdReturn.Id,
                        ReturnNo = createdReturn.ReturnNo,
                        SaleId = createdReturn.SaleId,
                        CustomerId = createdReturn.CustomerId,
                        TotalAmount = createdReturn.TotalAmount,
                        LineCount = validatedLines.Count
                    },
                    userId: null,
                    userName: null,
                    description: $"Return {createdReturn.ReturnNo} processed: {validatedLines.Count} lines, total {totalReturnAmount:C2}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // Offline-sync outbox, INSIDE the transaction (see CreateSale).
                if (_outbox != null)
                {
                    createdReturn.TotalAmount = totalReturnAmount;
                    await _outbox.EnqueueSaleReturnAsync(createdReturn, cancellationToken).ConfigureAwait(false);
                }

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return createdReturn;
            }
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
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
                // 1) Get the sale to void
                var sale = await _saleRepo.GetByIdAsync(saleId, cancellationToken).ConfigureAwait(false);
                if (sale == null)
                {
                    throw new ValidationException($"Sale {saleId} not found.");
                }

                // 2) Check if sale can be voided
                if (sale.Status == "Voided")
                {
                    throw new ValidationException($"Sale {saleId} is already voided.");
                }

                if (sale.Status == "Returned" || sale.Status == "PartiallyReturned")
                {
                    throw new ValidationException($"Cannot void a {sale.Status?.ToLower() ?? "returned"} sale. Process a return reversal instead.");
                }

                // 3) Get sale details for stock restoration
                var saleDetails = await _saleDetailRepo.GetBySaleIdAsync(saleId, cancellationToken).ConfigureAwait(false);

                // 4) Restore stock for each line item
                foreach (var detail in saleDetails)
                {
                    var incrementSuccess = await _productRepo.TryIncrementStockAsync(
                        detail.ProductId,
                        detail.Quantity,
                        0, // System user for void
                        $"Void sale #{saleId}: {reason}",
                        cancellationToken).ConfigureAwait(false);

                    if (!incrementSuccess)
                    {
                        throw new ValidationException($"Failed to restore stock for product {detail.ProductId}. Product may not exist.");
                    }

                    // Create stock movement for the void
                    await _stockMovementService.AddVoidMovementAsync(
                        saleId: saleId,
                        productId: detail.ProductId,
                        quantity: detail.Quantity,
                        unitCost: detail.UnitPrice,
                        locationId: sale.LocationId,
                        createdByUserId: 0, // System user
                        reason: $"Void sale #{saleId}: {reason}",
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                }

                // 5) Update sale status to Voided
                sale.Status = "Voided";
                await _saleRepo.UpdateAsync(sale, cancellationToken).ConfigureAwait(false);

                // 5) Reverse customer outstanding (credit the customer)
                // Credit only the unpaid/receivable portion; a fully paid sale has zero
                // receivable to reverse (audit finding F-01). Crediting the full
                // TotalAmount would over-credit partially paid sales.
                var unpaidAmount = Math.Round(sale.TotalAmount - sale.PaidAmount, 2, MidpointRounding.ToEven);
                if (sale.CustomerId > 0 && unpaidAmount > 0m)
                {
                    var credit = new CustomerOutstanding
                    {
                        CustomerId = sale.CustomerId,
                        SaleId = sale.Id,
                        TransactionDate = DateTime.UtcNow,
                        DebitAmount = 0m,
                        CreditAmount = unpaidAmount,
                        Balance = -unpaidAmount,
                        Description = $"Void sale #{sale.Id}: {reason}",
                        Status = "Open"
                    };
                    await _outstandingService.AddCustomerOutstandingAsync(credit, cancellationToken).ConfigureAwait(false);
                }

                // 6) Void the associated invoice if exists
                var invoices = await _invoiceService.GetBySaleIdAsync(saleId, cancellationToken);
                foreach (var invoice in invoices)
                {
                    if (invoice.Status == "Active")
                    {
                        invoice.Status = "Voided";
                        await _invoiceService.UpdateAsync(invoice, cancellationToken).ConfigureAwait(false);
                    }
                }

                // 7) Create stock movement for the void (header level)
                await _stockMovementService.AddVoidMovementAsync(
                    saleId: saleId,
                    productId: 0, // Header level
                    quantity: 0,
                    unitCost: 0,
                    locationId: sale.LocationId,
                    createdByUserId: 0,
                    reason: $"Void sale #{saleId}: {reason}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // 6) Audit log
                await _auditService.LogAsync(
                    entityName: nameof(Sale),
                    entityId: sale.Id,
                    action: "Void",
                    oldValues: new { Status = "Completed" },
                    newValues: new { Status = "Voided" },
                    userId: null,
                    userName: null,
                    description: $"Sale #{sale.Id} voided: {reason}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return sale;
            }
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }
    }
}
