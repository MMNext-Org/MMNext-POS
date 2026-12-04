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
    public class PurchaseService : IPurchaseService
    {
        private readonly IPurchaseRepository _repo;
        private readonly IPurchaseDetailRepository _detailRepo;
        private readonly IPurchaseReturnService _purchaseReturnService;
        private readonly IProductRepository _productRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly IStockMovementService _stockMovementService;
        private readonly IInvoiceNumberGenerator _invoiceNumberGenerator;
        private readonly IOutstandingService _outstandingService;
        private readonly IPaymentService _paymentService;
        private readonly IUserSession _userSession;

        public PurchaseService(
            IPurchaseRepository repo,
            IPurchaseDetailRepository detailRepo,
            IPurchaseReturnService purchaseReturnService,
            IProductRepository productRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            IStockMovementService stockMovementService,
            IInvoiceNumberGenerator invoiceNumberGenerator,
            IOutstandingService outstandingService,
            IPaymentService paymentService,
            IUserSession userSession)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _detailRepo = detailRepo ?? throw new ArgumentNullException(nameof(detailRepo));
            _purchaseReturnService = purchaseReturnService ?? throw new ArgumentNullException(nameof(purchaseReturnService));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _stockMovementService = stockMovementService ?? throw new ArgumentNullException(nameof(stockMovementService));
            _invoiceNumberGenerator = invoiceNumberGenerator ?? throw new ArgumentNullException(nameof(invoiceNumberGenerator));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public Task<Purchase?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _repo.GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Purchase>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _repo.GetAllAsync(cancellationToken);
        }

        public async Task<PagedResult<Purchase>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default)
        {
            return await _repo.GetPageAsync(page, pageSize, cancellationToken);
        }

        public Task<Purchase> AddAsync(Purchase purchase, CancellationToken cancellationToken = default)
        {
            if (purchase == null) throw new ArgumentNullException(nameof(purchase));
            return CreatePurchaseWithDetailsAsync(purchase, purchase.PurchaseDetails, cancellationToken);
        }

        public Task UpdateAsync(Purchase purchase, CancellationToken cancellationToken = default)
        {
            if (purchase == null) throw new ArgumentNullException(nameof(purchase));
            var actor = RequirePurchaseManager();

            return ExecuteInTransactionAsync(async () =>
            {
                var existing = await _repo.GetByIdForUpdateAsync(purchase.Id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                    throw new KeyNotFoundException($"Purchase {purchase.Id} not found");

                ValidatePurchaseFinancialInputs(purchase);
                if (!string.Equals(purchase.Status, existing.Status, StringComparison.Ordinal))
                    throw new ValidationException("Purchase status can only be changed through the supported lifecycle operations.");

                EnsureFinancialTermsUnchanged(existing, purchase);
                var details = await _detailRepo.GetByPurchaseIdForUpdateAsync(purchase.Id, cancellationToken).ConfigureAwait(false);
                ValidateHeaderDiscount(purchase, details);
                if (existing.LocationId != purchase.LocationId && details.Any(detail => detail.ReceivedQuantity != 0))
                {
                    throw new ValidationException("A purchase location cannot be changed after any goods have been received.");
                }

                purchase.CreatedByUserId = existing.CreatedByUserId;
                purchase.CreatedBy = existing.CreatedBy;
                purchase.UpdatedBy = actor.UserId;
                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(Purchase), purchase.Id, "Update", existing, purchase,
                    actor.UserId, actor.UserName, $"Updated purchase {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);
            }, cancellationToken);
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var actor = RequirePurchaseManager();
            return ExecuteInTransactionAsync(async () =>
            {
                var existing = await _repo.GetByIdForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing != null)
                {
                    var details = await _detailRepo.GetByPurchaseIdForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
                    if (existing.Status == "Received" || details.Any(detail => detail.ReceivedQuantity != 0))
                    {
                        throw new ValidationException("A purchase with received goods cannot be deleted because its stock and movement history must be preserved.");
                    }

                    var supplierOutstandings = await _outstandingService.GetAllSupplierOutstandingAsync(cancellationToken).ConfigureAwait(false);
                    var payments = await _paymentService.GetByPurchaseAsync(id, cancellationToken).ConfigureAwait(false);
                    if (supplierOutstandings.Any(outstanding => outstanding.PurchaseId == id) || payments.Count > 0)
                    {
                        throw new ValidationException("A purchase linked to supplier balance or payment history cannot be deleted. Preserve the records and use the supported purchase lifecycle instead.");
                    }
                }

                await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(Purchase), id, "Delete", existing, null, actor.UserId, actor.UserName,
                    $"Deleted purchase {existing?.InvoiceNo ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
            }, cancellationToken);
        }

        // Purchase Details
        public async Task<IReadOnlyList<PurchaseDetail>> GetPurchaseDetailsAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            return await _detailRepo.GetByPurchaseIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
        }

        public Task<PurchaseDetail> AddPurchaseDetailAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            var actor = RequirePurchaseManager();

            return ExecuteInTransactionAsync(async () =>
            {
                var (purchase, existingDetails) = await GetLockedEditablePurchaseLinesAsync(detail.PurchaseId, cancellationToken).ConfigureAwait(false);
                if (detail.ReceivedQuantity != 0)
                    throw new ValidationException("Received quantity can only be changed through the purchase receiving workflow.");
                var line = NormalizePurchaseDetail(detail);
                line.Id = 0;
                line.PurchaseId = purchase.Id;
                await ValidatePurchaseProductAsync(line.ProductId, cancellationToken).ConfigureAwait(false);

                var proposedDetails = existingDetails.Append(line).ToList();
                EnsureDirectLineMutationPreservesFinancialTerms(purchase, proposedDetails);

                var created = await _detailRepo.AddAsync(line, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(PurchaseDetail), created.Id, "Create", null, created,
                    actor.UserId, actor.UserName, "Created purchase detail", cancellationToken).ConfigureAwait(false);
                return created;
            }, cancellationToken);
        }

        public Task UpdatePurchaseDetailAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            if (detail.Id <= 0) throw new ValidationException("A saved purchase detail is required.");
            var actor = RequirePurchaseManager();

            return ExecuteInTransactionAsync(async () =>
            {
                var observed = await _detailRepo.GetByIdAsync(detail.Id, cancellationToken).ConfigureAwait(false);
                if (observed == null)
                    throw new KeyNotFoundException($"Purchase detail {detail.Id} not found");

                var (purchase, existingDetails) = await GetLockedEditablePurchaseLinesAsync(observed.PurchaseId, cancellationToken).ConfigureAwait(false);
                var existing = existingDetails.FirstOrDefault(candidate => candidate.Id == detail.Id);
                if (existing == null)
                    throw new KeyNotFoundException($"Purchase detail {detail.Id} no longer belongs to purchase {observed.PurchaseId}");
                if (detail.PurchaseId != existing.PurchaseId)
                    throw new ValidationException("A purchase detail cannot be moved to another purchase.");
                if (detail.ReceivedQuantity != existing.ReceivedQuantity)
                    throw new ValidationException("Received quantity can only be changed through the purchase receiving workflow.");

                var updated = NormalizePurchaseDetail(detail);
                updated.Id = existing.Id;
                updated.PurchaseId = existing.PurchaseId;
                updated.ReceivedQuantity = existing.ReceivedQuantity;
                await ValidatePurchaseProductAsync(updated.ProductId, cancellationToken).ConfigureAwait(false);

                var proposedDetails = existingDetails.Select(candidate => candidate.Id == existing.Id ? updated : candidate).ToList();
                EnsureDirectLineMutationPreservesFinancialTerms(purchase, proposedDetails);

                await _detailRepo.UpdateAsync(updated, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(PurchaseDetail), updated.Id, "Update", existing, updated,
                    actor.UserId, actor.UserName, "Updated purchase detail", cancellationToken).ConfigureAwait(false);
            }, cancellationToken);
        }

        public Task DeletePurchaseDetailAsync(int id, CancellationToken cancellationToken = default)
        {
            if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
            var actor = RequirePurchaseManager();

            return ExecuteInTransactionAsync(async () =>
            {
                var observed = await _detailRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
                if (observed == null)
                    throw new KeyNotFoundException($"Purchase detail {id} not found");

                var (purchase, existingDetails) = await GetLockedEditablePurchaseLinesAsync(observed.PurchaseId, cancellationToken).ConfigureAwait(false);
                var existing = existingDetails.FirstOrDefault(candidate => candidate.Id == id);
                if (existing == null)
                    throw new KeyNotFoundException($"Purchase detail {id} no longer belongs to purchase {observed.PurchaseId}");

                var proposedDetails = existingDetails.Where(candidate => candidate.Id != id).ToList();
                EnsureDirectLineMutationPreservesFinancialTerms(purchase, proposedDetails);

                await _detailRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(PurchaseDetail), id, "Delete", existing, null,
                    actor.UserId, actor.UserName, $"Deleted purchase detail {id}", cancellationToken).ConfigureAwait(false);
            }, cancellationToken);
        }

        // Purchase with details
        public async Task<Purchase> CreatePurchaseWithDetailsAsync(Purchase purchase, IEnumerable<PurchaseDetail> details, CancellationToken cancellationToken = default)
        {
            if (purchase == null) throw new ArgumentNullException(nameof(purchase));
            if (details == null) throw new ArgumentNullException(nameof(details));
            var actor = RequirePurchaseManager();

            var detailList = details as IList<PurchaseDetail> ?? details.ToList();
            if (detailList.Count == 0)
            {
                throw new ValidationException("A purchase must have at least one line item.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var initialStatus = string.IsNullOrWhiteSpace(purchase.Status) ? "Active" : purchase.Status.Trim();
                if (!string.Equals(initialStatus, "Active", StringComparison.Ordinal))
                {
                    throw new ValidationException("A new purchase must start as Active; use the supported lifecycle operations for later status changes.");
                }
                purchase.Status = initialStatus;

                // 1) Aggregate duplicate lines (ProductId → sum Quantity, last UnitPrice wins).
                var aggregated = AggregateDuplicateLines(detailList);

                // 2) Round money per line (banker's half-even) and sum for the header.
                var rounded = RoundLines(aggregated);
                purchase.TotalAmount = rounded.Sum(l => l.UnitPrice * l.Quantity);
                purchase.NetAmount = CalculateNetAmount(purchase, rounded);
                ValidatePurchaseFinancialInputs(purchase);
                ValidateHeaderDiscount(purchase, rounded);
                if (purchase.PaidAmount < 0m)
                {
                    throw new ValidationException("Paid amount cannot be negative.");
                }
                if (purchase.PaidAmount > purchase.NetAmount)
                {
                    throw new ValidationException("Paid amount cannot exceed the net amount.");
                }
                if (purchase.PurchaseDate == default) purchase.PurchaseDate = DateTime.UtcNow;
                if (string.IsNullOrWhiteSpace(purchase.Status)) purchase.Status = "Active";

                // 3) Validate products without changing inventory. A purchase is an
                //    order until goods are physically received.
                purchase.CreatedByUserId = actor.UserId;
                purchase.CreatedBy = actor.UserId;
                purchase.UpdatedBy = actor.UserId;
                foreach (var d in rounded)
                {
                    var product = await _productRepo.GetByIdAsync(d.ProductId, cancellationToken).ConfigureAwait(false);
                    if (product == null)
                    {
                        throw new ValidationException($"Product {d.ProductId} not found.");
                    }
                }

                // 4) Persist purchase header + details; stock is posted by ReceivePurchaseAsync.
                var created = await _repo.AddAsync(purchase, cancellationToken).ConfigureAwait(false);
                foreach (var d in rounded)
                {
                    d.PurchaseId = created.Id;
                    d.LineTotal = d.Quantity * d.UnitPrice - d.DiscountAmount + d.TaxAmount;
                    await _detailRepo.AddAsync(d, cancellationToken).ConfigureAwait(false);
                }

                // 5) Auto-generated purchase-order number (PUR-YYYY-NNNNNN) on a
                //    separate sequence from invoices.
                var poNo = await _invoiceNumberGenerator.NextAsync("PUR", cancellationToken).ConfigureAwait(false);
                created.InvoiceNo = poNo;
                await _repo.UpdateAsync(created, cancellationToken).ConfigureAwait(false);

                // 6) Supplier outstanding if NetAmount > PaidAmount.
                //    SupplierOutstanding uses CreditAmount for "amount owed to
                //    supplier" (opposite of CustomerOutstanding's AR convention).
                var owed = created.NetAmount - created.PaidAmount;
                if (created.SupplierId > 0 && owed > 0m)
                {
                    await _outstandingService.AddSupplierOutstandingAsync(new SupplierOutstanding
                    {
                        SupplierId = created.SupplierId,
                        PurchaseId = created.Id,
                        TransactionDate = created.PurchaseDate,
                        DebitAmount = 0m,
                        CreditAmount = owed,
                        Balance = owed,
                        Description = $"Auto from purchase {poNo}",
                        Status = "Open"
                    }, cancellationToken).ConfigureAwait(false);
                }

                // 7) Required audit INSIDE the transaction so an order cannot commit unaudited.
                await _auditService.LogRequiredAsync(
                    entityName: nameof(Purchase),
                    entityId: created.Id,
                    action: "Create",
                    oldValues: null,
                    newValues: new
                    {
                        PurchaseId = created.Id,
                        PurchaseOrderNo = poNo,
                        SupplierId = created.SupplierId,
                        NetAmount = created.NetAmount,
                        LineCount = rounded.Count
                    },
                    userId: actor.UserId,
                    userName: actor.UserName,
                    description: $"Purchase {poNo} posted: {rounded.Count} lines, total {created.NetAmount:C2}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // 8) Create a payment record only for the amount actually paid.
                //    This links the payment to the purchase so the accountant can track
                //    what was paid to suppliers.
                if (created.NetAmount > 0m && created.PaidAmount > 0m && created.SupplierId > 0)
                {
                    var payment = new Payment
                    {
                        PaymentNo = $"PUR-{poNo}",
                        PaymentType = "Supplier",
                        PurchaseId = created.Id,
                        SupplierId = created.SupplierId,
                        Amount = created.PaidAmount,
                        Method = "Cash",
                        PaymentDate = created.PurchaseDate,
                        Status = "Completed",
                        Description = $"Payment for purchase {poNo}"
                    };
                    await _paymentService.AddAsync(payment, cancellationToken).ConfigureAwait(false);
                }

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return created;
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

        public async Task<Purchase> UpdatePurchaseWithDetailsAsync(Purchase purchase, IEnumerable<PurchaseDetail> details, CancellationToken cancellationToken = default)
        {
            if (purchase == null) throw new ArgumentNullException(nameof(purchase));
            if (details == null) throw new ArgumentNullException(nameof(details));
            var actor = RequirePurchaseManager();

            var detailList = details as IList<PurchaseDetail> ?? details.ToList();
            if (detailList.Count == 0)
            {
                throw new ValidationException("A purchase must have at least one line item.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var existing = await _repo.GetByIdForUpdateAsync(purchase.Id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                {
                    throw new KeyNotFoundException($"Purchase {purchase.Id} not found");
                }

                ValidatePurchaseFinancialInputs(purchase);
                if (!string.Equals(purchase.Status, existing.Status, StringComparison.Ordinal))
                {
                    throw new ValidationException("Purchase status can only be changed through the supported lifecycle operations.");
                }

                var existingDetails = (await _detailRepo.GetByPurchaseIdForUpdateAsync(purchase.Id, cancellationToken).ConfigureAwait(false)).ToList();
                if (existing.Status != "Active" || existingDetails.Any(d => d.ReceivedQuantity != 0))
                {
                    throw new ValidationException("Purchase lines can only be changed while the order is Active and no goods have been received.");
                }

                var roundedDetails = RoundLines(AggregateDuplicateLines(detailList));
                purchase.TotalAmount = roundedDetails.Sum(d => d.UnitPrice * d.Quantity);
                purchase.NetAmount = CalculateNetAmount(purchase, roundedDetails);
                ValidateHeaderDiscount(purchase, roundedDetails);
                EnsureFinancialTermsUnchanged(existing, purchase);
                if (purchase.PaidAmount < 0m)
                {
                    throw new ValidationException("Paid amount cannot be negative.");
                }
                if (purchase.PaidAmount > purchase.NetAmount)
                {
                    throw new ValidationException("Paid amount cannot exceed the net amount.");
                }

                foreach (var detail in roundedDetails)
                {
                    var product = await _productRepo.GetByIdAsync(detail.ProductId, cancellationToken).ConfigureAwait(false);
                    if (product == null)
                    {
                        throw new ValidationException($"Product {detail.ProductId} not found.");
                    }
                }

                purchase.CreatedByUserId = existing.CreatedByUserId;
                purchase.CreatedBy = existing.CreatedBy;
                purchase.UpdatedBy = actor.UserId;
                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
                foreach (var existingDetail in existingDetails)
                {
                    await _detailRepo.DeleteAsync(existingDetail.Id, cancellationToken).ConfigureAwait(false);
                }

                foreach (var detail in roundedDetails)
                {
                    detail.PurchaseId = purchase.Id;
                    detail.ReceivedQuantity = 0;
                    detail.LineTotal = detail.Quantity * detail.UnitPrice - detail.DiscountAmount + detail.TaxAmount;
                    await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
                }

                await _auditService.LogRequiredAsync(
                    nameof(Purchase), purchase.Id, "Update", existing, purchase, actor.UserId, actor.UserName,
                    $"Updated purchase {purchase.InvoiceNo} with details", cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return purchase;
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

        // Purchase lifecycle
        public async Task<Purchase> ReceivePurchaseAsync(int purchaseId, int receivedByUserId, IEnumerable<(int detailId, int receivedQuantity)> receivedItems, CancellationToken cancellationToken = default)
        {
            var actor = RequirePurchaseManager();
            var requestedItems = receivedItems?.ToList() ?? throw new ArgumentNullException(nameof(receivedItems));
            if (requestedItems.Select(item => item.detailId).Distinct().Count() != requestedItems.Count)
            {
                throw new ValidationException("A purchase detail can only appear once in a receipt request.");
            }

            var receivingUserId = actor.UserId;

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var purchase = await _repo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                if (purchase == null)
                    throw new KeyNotFoundException($"Purchase {purchaseId} not found");

                if (!PurchaseReceiptRules.IsReceivableStatus(purchase.Status))
                    throw new InvalidOperationException($"Cannot receive purchase with status {purchase.Status}");

                var details = await _detailRepo.GetByPurchaseIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                var movementDetails = new List<PurchaseDetail>();
                var receiptChanges = new List<(PurchaseDetail Detail, int ReceivedQuantity, int QuantityDelta)>();

                foreach (var item in requestedItems)
                {
                    var detail = details.FirstOrDefault(d => d.Id == item.detailId);
                    if (detail == null)
                    {
                        throw new ValidationException($"Purchase detail {item.detailId} does not belong to purchase {purchaseId}.");
                    }

                    if (!PurchaseReceiptRules.IsValidCumulativeQuantity(item.receivedQuantity, detail.ReceivedQuantity, detail.Quantity))
                    {
                        throw new ValidationException(
                            $"Received quantity for purchase detail {detail.Id} must be between {detail.ReceivedQuantity} and {detail.Quantity}.");
                    }

                    if (purchase.Status == "Received" && item.receivedQuantity != detail.ReceivedQuantity)
                    {
                        throw new InvalidOperationException($"Cannot receive purchase with status {purchase.Status}");
                    }

                    var quantityDelta = item.receivedQuantity - detail.ReceivedQuantity;
                    receiptChanges.Add((detail, item.receivedQuantity, quantityDelta));
                }

                foreach (var change in receiptChanges
                    .Where(change => change.QuantityDelta != 0)
                    .OrderBy(change => change.Detail.ProductId)
                    .ThenBy(change => change.Detail.Id))
                {
                    var detail = change.Detail;
                    var quantityDelta = change.QuantityDelta;
                    detail.ReceivedQuantity = change.ReceivedQuantity;
                    await _detailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);

                    var ok = await _productRepo.TryIncrementStockAsync(
                        detail.ProductId, quantityDelta, receivingUserId, $"Purchase Receive - {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);
                    if (!ok)
                    {
                        throw new ValidationException($"Product {detail.ProductId} not found.");
                    }

                    movementDetails.Add(new PurchaseDetail
                    {
                        Id = detail.Id,
                        PurchaseId = detail.PurchaseId,
                        ProductId = detail.ProductId,
                        Quantity = quantityDelta,
                        UnitPrice = detail.UnitPrice,
                        DiscountAmount = detail.DiscountAmount,
                        TaxAmount = detail.TaxAmount,
                        LineTotal = detail.LineTotal,
                        Notes = detail.Notes
                    });
                }

                if (movementDetails.Count == 0)
                {
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return purchase;
                }

                purchase.Status = details.All(d => d.ReceivedQuantity >= d.Quantity) ? "Received" : "PartiallyReceived";
                purchase.UpdatedBy = receivingUserId;

                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

                // Stock movement + audit inside the transaction.
                await _stockMovementService.AddPurchaseMovementAsync(purchase, movementDetails, receivingUserId, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    entityName: nameof(Purchase),
                    entityId: purchase.Id,
                    action: "Receive",
                    oldValues: null,
                    newValues: purchase,
                    userId: actor.UserId,
                    userName: actor.UserName,
                    description: $"Received purchase {purchase.InvoiceNo}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return purchase;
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

        public Task<Purchase> HoldPurchaseAsync(int purchaseId, int userId, string? reason = null, CancellationToken cancellationToken = default)
        {
            var actor = RequirePurchaseManager();
            return ExecuteInTransactionAsync(async () =>
            {
                var purchase = await _repo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                if (purchase == null)
                    throw new KeyNotFoundException($"Purchase {purchaseId} not found");
                if (purchase.Status is not "Active" and not "PartiallyReceived")
                    throw new InvalidOperationException($"Cannot hold purchase with status {purchase.Status}");

                purchase.Status = "Hold";
                purchase.UpdatedBy = actor.UserId;
                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(Purchase), purchase.Id, "Hold", null, purchase,
                    actor.UserId, actor.UserName, $"Held purchase {purchase.InvoiceNo}: {reason ?? "No reason provided"}", cancellationToken).ConfigureAwait(false);
                return purchase;
            }, cancellationToken);
        }

        public Task<Purchase> ReleasePurchaseAsync(int purchaseId, int userId, CancellationToken cancellationToken = default)
        {
            var actor = RequirePurchaseManager();
            return ExecuteInTransactionAsync(async () =>
            {
                var purchase = await _repo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                if (purchase == null)
                    throw new KeyNotFoundException($"Purchase {purchaseId} not found");
                if (purchase.Status != "Hold")
                    throw new InvalidOperationException($"Cannot release purchase with status {purchase.Status}");

                var details = await _detailRepo.GetByPurchaseIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                purchase.Status = details.Any(detail => detail.ReceivedQuantity != 0) ? "PartiallyReceived" : "Active";
                purchase.UpdatedBy = actor.UserId;
                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(Purchase), purchase.Id, "Release", null, purchase,
                    actor.UserId, actor.UserName, $"Released purchase {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);
                return purchase;
            }, cancellationToken);
        }

        public Task<Purchase> CancelPurchaseAsync(int purchaseId, int userId, string? reason = null, CancellationToken cancellationToken = default)
        {
            var actor = RequirePurchaseManager();
            return ExecuteInTransactionAsync(async () =>
            {
                var purchase = await _repo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                if (purchase == null)
                    throw new KeyNotFoundException($"Purchase {purchaseId} not found");
                if (purchase.Status is not "Active" and not "Hold" and not "PartiallyReceived")
                    throw new InvalidOperationException($"Cannot cancel purchase with status {purchase.Status}");

                purchase.Status = "Cancelled";
                purchase.UpdatedBy = actor.UserId;
                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(nameof(Purchase), purchase.Id, "Cancel", null, purchase,
                    actor.UserId, actor.UserName, $"Cancelled purchase {purchase.InvoiceNo}: {reason ?? "No reason provided"}", cancellationToken).ConfigureAwait(false);
                return purchase;
            }, cancellationToken);
        }

        // Purchase Returns
        public Task<PurchaseReturn?> GetPurchaseReturnByIdAsync(int id, CancellationToken cancellationToken = default)
            => _purchaseReturnService.GetByIdAsync(id, cancellationToken);

        public async Task<IReadOnlyList<PurchaseReturn>> GetPurchaseReturnsAsync(
            int? supplierId = null,
            string? status = null,
            CancellationToken cancellationToken = default)
        {
            var all = await _purchaseReturnService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all
                .Where(returnOrder => !supplierId.HasValue || returnOrder.SupplierId == supplierId.Value)
                .Where(returnOrder => string.IsNullOrWhiteSpace(status)
                    || string.Equals(returnOrder.Status, status, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(returnOrder => returnOrder.ReturnDate)
                .ToList();
        }

        public Task<PurchaseReturn> CreatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default)
            => _purchaseReturnService.CreatePurchaseReturnAsync(returnOrder, details, cancellationToken);

        public Task<PurchaseReturn> UpdatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default)
            => _purchaseReturnService.UpdatePurchaseReturnAsync(returnOrder, details, cancellationToken);

        public Task<PurchaseReturn> ReceivePurchaseReturnAsync(
            int returnId,
            int receivedByUserId,
            IEnumerable<(int detailId, int receivedQuantity)> receivedItems,
            CancellationToken cancellationToken = default)
            => _purchaseReturnService.ReceivePurchaseReturnAsync(returnId, receivedItems, cancellationToken);

        public Task DeletePurchaseReturnAsync(int id, CancellationToken cancellationToken = default)
            => _purchaseReturnService.DeleteAsync(id, cancellationToken);

        public async Task<int> GetAvailableStockAsync(int productId, CancellationToken cancellationToken = default)
        {
            var product = await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
            return product?.StockQuantity ?? 0;
        }

        public async Task<bool> HasSufficientStockAsync(int productId, int quantity, CancellationToken cancellationToken = default)
        {
            var available = await GetAvailableStockAsync(productId, cancellationToken).ConfigureAwait(false);
            return available >= quantity;
        }

        private static decimal CalculateNetAmount(Purchase purchase, IEnumerable<PurchaseDetail> details)
        {
            var lineTotals = details.Sum(detail =>
                detail.Quantity * detail.UnitPrice - detail.DiscountAmount + detail.TaxAmount);
            return lineTotals - purchase.DiscountAmount + purchase.TaxAmount;
        }

        private async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(action);
            if (_unitOfWork.Transaction != null)
            {
                throw new InvalidOperationException("Purchase operations must own their transaction and cannot join an ambient transaction.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await action().ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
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

        private async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(action);
            if (_unitOfWork.Transaction != null)
            {
                throw new InvalidOperationException("Purchase operations must own their transaction and cannot join an ambient transaction.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await action().ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return result;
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

        private (int UserId, string? UserName) RequirePurchaseManager()
        {
            if (!_userSession.IsAuthenticated)
            {
                throw new UnauthorizedAccessException("Sign in before changing purchase orders.");
            }

            var user = _userSession.CurrentUser;
            if (user == null || user.Id <= 0)
            {
                throw new UnauthorizedAccessException("The signed-in user identity is invalid.");
            }

            if (!_userSession.HasRole("Admin") && !_userSession.HasRole("Manager"))
            {
                throw new UnauthorizedAccessException("Only Admin or Manager users can change purchase orders.");
            }

            return (user.Id, string.IsNullOrWhiteSpace(user.Username) ? user.FullName : user.Username);
        }

        private static void ValidatePurchaseFinancialInputs(Purchase purchase)
        {
            if (purchase.DiscountAmount < 0m)
            {
                throw new ValidationException("Purchase discount cannot be negative.");
            }
            if (purchase.TaxAmount < 0m)
            {
                throw new ValidationException("Purchase tax cannot be negative.");
            }
            if (purchase.PaidAmount < 0m)
            {
                throw new ValidationException("Paid amount cannot be negative.");
            }
        }

        private static void ValidateHeaderDiscount(Purchase purchase, IEnumerable<PurchaseDetail> details)
        {
            var preHeaderDiscountAmount = details.Sum(detail =>
                detail.Quantity * detail.UnitPrice - detail.DiscountAmount + detail.TaxAmount);
            if (purchase.DiscountAmount > preHeaderDiscountAmount)
            {
                throw new ValidationException("Purchase discount cannot exceed the amount before the header discount is applied.");
            }
        }

        private static void ValidatePurchaseLineDiscount(PurchaseDetail detail)
        {
            var grossAmount = detail.Quantity * Math.Round(detail.UnitPrice, 2, MidpointRounding.ToEven);
            var discountAmount = Math.Round(detail.DiscountAmount, 2, MidpointRounding.ToEven);
            if (discountAmount > grossAmount)
            {
                throw new ValidationException("Line discount cannot exceed the line gross amount.");
            }
        }

        private async Task<(Purchase Purchase, List<PurchaseDetail> Details)> GetLockedEditablePurchaseLinesAsync(
            int purchaseId,
            CancellationToken cancellationToken)
        {
            var purchase = await _repo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null)
            {
                throw new KeyNotFoundException($"Purchase {purchaseId} not found");
            }

            var details = (await _detailRepo.GetByPurchaseIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false)).ToList();
            if (purchase.Status != "Active" || details.Any(detail => detail.ReceivedQuantity != 0))
            {
                throw new ValidationException("Purchase lines can only be changed while the order is Active and no goods have been received.");
            }

            return (purchase, details);
        }

        private static PurchaseDetail NormalizePurchaseDetail(PurchaseDetail detail)
        {
            if (detail.ProductId <= 0)
            {
                throw new ValidationException("A valid product is required for every purchase line.");
            }
            if (detail.Quantity <= 0)
            {
                throw new ValidationException("Line quantity must be positive.");
            }
            if (detail.UnitPrice < 0m)
            {
                throw new ValidationException("Line unit price must be non-negative.");
            }
            if (detail.DiscountAmount < 0m)
            {
                throw new ValidationException("Line discount cannot be negative.");
            }
            if (detail.TaxAmount < 0m)
            {
                throw new ValidationException("Line tax cannot be negative.");
            }

            var normalized = new PurchaseDetail
            {
                Id = detail.Id,
                PurchaseId = detail.PurchaseId,
                ProductId = detail.ProductId,
                Quantity = detail.Quantity,
                ReceivedQuantity = detail.ReceivedQuantity,
                UnitPrice = Math.Round(detail.UnitPrice, 2, MidpointRounding.ToEven),
                DiscountAmount = Math.Round(detail.DiscountAmount, 2, MidpointRounding.ToEven),
                TaxAmount = Math.Round(detail.TaxAmount, 2, MidpointRounding.ToEven),
                Notes = detail.Notes
            };
            ValidatePurchaseLineDiscount(normalized);
            normalized.LineTotal = normalized.Quantity * normalized.UnitPrice
                - normalized.DiscountAmount + normalized.TaxAmount;
            return normalized;
        }

        private async Task ValidatePurchaseProductAsync(int productId, CancellationToken cancellationToken)
        {
            if (await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false) == null)
            {
                throw new ValidationException($"Product {productId} not found.");
            }
        }

        private static void EnsureDirectLineMutationPreservesFinancialTerms(
            Purchase purchase,
            IReadOnlyCollection<PurchaseDetail> proposedDetails)
        {
            if (proposedDetails.Count == 0)
            {
                throw new ValidationException("A purchase must have at least one line item.");
            }

            var normalized = proposedDetails.Select(NormalizePurchaseDetail).ToList();
            ValidateHeaderDiscount(purchase, normalized);
            var totalAmount = normalized.Sum(detail => detail.Quantity * detail.UnitPrice);
            var netAmount = CalculateNetAmount(purchase, normalized);
            if (totalAmount != purchase.TotalAmount || netAmount != purchase.NetAmount)
            {
                throw new ValidationException("A purchase detail change cannot alter the saved order totals or linked supplier balances.");
            }
        }

        private static void EnsureFinancialTermsUnchanged(Purchase existing, Purchase updated)
        {
            if (existing.SupplierId != updated.SupplierId
                || existing.PurchaseDate.Date != updated.PurchaseDate.Date
                || existing.TotalAmount != updated.TotalAmount
                || existing.DiscountAmount != updated.DiscountAmount
                || existing.TaxAmount != updated.TaxAmount
                || existing.NetAmount != updated.NetAmount
                || existing.PaidAmount != updated.PaidAmount)
            {
                throw new ValidationException("Supplier, purchase date, and financial terms cannot be changed after saving because linked supplier balances and payments are not recalculated.");
            }
        }

        /// <summary>
        /// Combines repeated lines for the same product into one line. The
        /// last-seen UnitPrice wins, and quantities are summed. Throws if any
        /// line has a non-positive quantity.
        /// </summary>
        internal static IList<PurchaseDetail> AggregateDuplicateLines(IList<PurchaseDetail> input)
        {
            var byProduct = new Dictionary<int, PurchaseDetail>();
            var order = new List<int>();
            foreach (var d in input)
            {
                if (d.ProductId <= 0)
                {
                    throw new ValidationException("A valid product is required for every purchase line.");
                }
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
                    throw new ValidationException("Line discount cannot be negative.");
                }
                if (d.TaxAmount < 0m)
                {
                    throw new ValidationException("Line tax cannot be negative.");
                }
                ValidatePurchaseLineDiscount(d);
                if (byProduct.TryGetValue(d.ProductId, out var existing))
                {
                    existing.Quantity += d.Quantity;
                    existing.UnitPrice = d.UnitPrice;
                    existing.DiscountAmount += d.DiscountAmount;
                    existing.TaxAmount += d.TaxAmount;
                }
                else
                {
                    byProduct[d.ProductId] = new PurchaseDetail
                    {
                        ProductId = d.ProductId,
                        Quantity = d.Quantity,
                        UnitPrice = d.UnitPrice,
                        DiscountAmount = d.DiscountAmount,
                        TaxAmount = d.TaxAmount
                    };
                    order.Add(d.ProductId);
                }
            }
            return order.Select(pid => byProduct[pid]).ToList();
        }

        /// <summary>
        /// Rounds each line's monetary fields to 2 decimal places using
        /// banker's half-even (MidpointRounding.ToEven). Returns the same
        /// input list (in-place rounding).
        /// </summary>
        internal static IList<PurchaseDetail> RoundLines(IList<PurchaseDetail> input)
        {
            foreach (var d in input)
            {
                d.UnitPrice = Math.Round(d.UnitPrice, 2, MidpointRounding.ToEven);
                d.DiscountAmount = Math.Round(d.DiscountAmount, 2, MidpointRounding.ToEven);
                d.TaxAmount = Math.Round(d.TaxAmount, 2, MidpointRounding.ToEven);
                ValidatePurchaseLineDiscount(d);
            }
            return input;
        }
    }
}
