using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using ValidationException = MMNextPOS.Domain.Models.ValidationException;

namespace MMNextPOS.Application.Services
{
    public sealed class PurchaseReturnService : IPurchaseReturnService
    {
        private const string ActiveStatus = "Active";
        private const string PartiallyReceivedStatus = "PartiallyReceived";
        private const string ReceivedStatus = "Received";
        private const string CancelledStatus = "Cancelled";

        private readonly IPurchaseReturnRepository _repo;
        private readonly IPurchaseReturnDetailRepository _detailRepo;
        private readonly IPurchaseRepository _purchaseRepo;
        private readonly IPurchaseDetailRepository _purchaseDetailRepo;
        private readonly IProductRepository _productRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IStockMovementService _stockMovementService;
        private readonly IAuditService _auditService;
        private readonly IReturnNumberGenerator _returnNumberGenerator;
        private readonly IUserSession _userSession;

        public PurchaseReturnService(
            IPurchaseReturnRepository repo,
            IPurchaseReturnDetailRepository detailRepo,
            IPurchaseRepository purchaseRepo,
            IPurchaseDetailRepository purchaseDetailRepo,
            IProductRepository productRepo,
            IUnitOfWork unitOfWork,
            IStockMovementService stockMovementService,
            IAuditService auditService,
            IReturnNumberGenerator returnNumberGenerator,
            IUserSession userSession)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _detailRepo = detailRepo ?? throw new ArgumentNullException(nameof(detailRepo));
            _purchaseRepo = purchaseRepo ?? throw new ArgumentNullException(nameof(purchaseRepo));
            _purchaseDetailRepo = purchaseDetailRepo ?? throw new ArgumentNullException(nameof(purchaseDetailRepo));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _stockMovementService = stockMovementService ?? throw new ArgumentNullException(nameof(stockMovementService));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _returnNumberGenerator = returnNumberGenerator ?? throw new ArgumentNullException(nameof(returnNumberGenerator));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public Task<PurchaseReturn?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<PurchaseReturn>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public Task<PagedResult<PurchaseReturn>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default)
            => _repo.GetPageAsync(page, pageSize, cancellationToken);

        public async Task<IReadOnlyList<PurchaseReturnDetail>> GetPurchaseReturnDetailsAsync(
            int purchaseReturnId,
            CancellationToken cancellationToken = default)
        {
            if (purchaseReturnId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(purchaseReturnId));
            }

            var all = await _detailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(detail => detail.PurchaseReturnId == purchaseReturnId).ToList();
        }

        public async Task<PurchaseReturn> CreatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(returnOrder);
            var requestedDetails = MaterializeDetails(details);
            var actor = GetRequiredActor();

            return await ExecuteInTransactionAsync(async () =>
            {
                if (returnOrder.Id != 0)
                {
                    throw new ValidationException("A new supplier return must not already have an ID.");
                }

                var purchase = await GetPurchaseForUpdateAsync(returnOrder.PurchaseId, cancellationToken).ConfigureAwait(false);
                EnsureSupplierMatches(returnOrder.SupplierId, purchase.SupplierId);
                if (!string.IsNullOrWhiteSpace(returnOrder.Status)
                    && !string.Equals(returnOrder.Status, ActiveStatus, StringComparison.OrdinalIgnoreCase))
                {
                    throw new ValidationException("A new supplier return must start in Active status.");
                }

                var sourceLines = await _purchaseDetailRepo
                    .GetByPurchaseIdForUpdateAsync(purchase.Id, cancellationToken)
                    .ConfigureAwait(false);
                var reservations = await GetReservedQuantitiesAsync(
                        purchase.Id, sourceLines, excludeReturnId: null, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
                var normalizedDetails = NormalizeRequestedDetails(requestedDetails, sourceLines, reservations);
                var returnNo = await _returnNumberGenerator.NextAsync("PR", cancellationToken).ConfigureAwait(false);

                var created = new PurchaseReturn
                {
                    ReturnNo = returnNo,
                    PurchaseId = purchase.Id,
                    SupplierId = purchase.SupplierId,
                    ReturnDate = returnOrder.ReturnDate == default ? DateTime.UtcNow : returnOrder.ReturnDate,
                    TotalAmount = normalizedDetails.Sum(detail => detail.LineTotal),
                    Reason = returnOrder.Reason,
                    Status = ActiveStatus,
                    Notes = returnOrder.Notes,
                    CreatedByUserId = actor.UserId,
                    CreatedBy = actor.UserId,
                    UpdatedBy = actor.UserId,
                    CreatedAt = DateTime.UtcNow,
                    UpdatedAt = DateTime.UtcNow
                };

                created = await _repo.AddAsync(created, cancellationToken).ConfigureAwait(false);
                var savedDetails = new List<PurchaseReturnDetail>(normalizedDetails.Count);
                foreach (var detail in normalizedDetails)
                {
                    detail.PurchaseReturnId = created.Id;
                    detail.CreatedBy = actor.UserId;
                    detail.UpdatedBy = actor.UserId;
                    detail.CreatedAt = DateTime.UtcNow;
                    detail.UpdatedAt = DateTime.UtcNow;
                    savedDetails.Add(await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false));
                }

                created.PurchaseReturnDetails = savedDetails;
                // Creation reserves already-received purchase quantities but does not move stock.
                await _auditService.LogRequiredAsync(
                    nameof(PurchaseReturn),
                    created.Id,
                    "Create",
                    null,
                    HeaderAuditSnapshot(created, savedDetails),
                    actor.UserId,
                    actor.UserName,
                    $"Created supplier return {created.ReturnNo}",
                    cancellationToken).ConfigureAwait(false);

                return created;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<PurchaseReturn> UpdatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(returnOrder);
            var requestedDetails = MaterializeDetails(details);
            var actor = GetRequiredActor();

            return await ExecuteInTransactionAsync(async () =>
            {
                var existing = await GetReturnForUpdateAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
                EnsureEditableWithoutReceipt(existing);
                if (returnOrder.PurchaseId != existing.PurchaseId)
                {
                    throw new ValidationException("A supplier return cannot be moved to a different purchase.");
                }
                EnsureSupplierMatches(returnOrder.SupplierId, existing.SupplierId);

                var purchase = await GetPurchaseForUpdateAsync(existing.PurchaseId, cancellationToken).ConfigureAwait(false);
                var sourceLines = await _purchaseDetailRepo
                    .GetByPurchaseIdForUpdateAsync(purchase.Id, cancellationToken)
                    .ConfigureAwait(false);
                var existingDetails = await GetReturnDetailsForUpdateAsync(existing.Id, cancellationToken).ConfigureAwait(false);
                EnsureNoPostedReceipt(existing, existingDetails);
                var reservations = await GetReservedQuantitiesAsync(
                        purchase.Id, sourceLines, existing.Id, cancellationToken)
                    .ConfigureAwait(false);
                var normalizedDetails = NormalizeRequestedDetails(requestedDetails, sourceLines, reservations);
                var oldSnapshot = HeaderAuditSnapshot(existing, existingDetails);

                existing.ReturnDate = returnOrder.ReturnDate == default ? existing.ReturnDate : returnOrder.ReturnDate;
                existing.TotalAmount = normalizedDetails.Sum(detail => detail.LineTotal);
                existing.Reason = returnOrder.Reason;
                existing.Notes = returnOrder.Notes;
                existing.UpdatedBy = actor.UserId;
                existing.UpdatedAt = DateTime.UtcNow;
                await _repo.UpdateAsync(existing, cancellationToken).ConfigureAwait(false);

                foreach (var oldDetail in existingDetails)
                {
                    await _detailRepo.DeleteAsync(oldDetail.Id, cancellationToken).ConfigureAwait(false);
                }

                var savedDetails = new List<PurchaseReturnDetail>(normalizedDetails.Count);
                foreach (var detail in normalizedDetails)
                {
                    detail.PurchaseReturnId = existing.Id;
                    detail.CreatedBy = actor.UserId;
                    detail.UpdatedBy = actor.UserId;
                    detail.CreatedAt = DateTime.UtcNow;
                    detail.UpdatedAt = DateTime.UtcNow;
                    savedDetails.Add(await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false));
                }

                existing.PurchaseReturnDetails = savedDetails;
                await _auditService.LogRequiredAsync(
                    nameof(PurchaseReturn),
                    existing.Id,
                    "Update",
                    oldSnapshot,
                    HeaderAuditSnapshot(existing, savedDetails),
                    actor.UserId,
                    actor.UserName,
                    $"Updated supplier return {existing.ReturnNo}",
                    cancellationToken).ConfigureAwait(false);

                return existing;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<PurchaseReturn> ReceivePurchaseReturnAsync(
            int returnId,
            IEnumerable<(int detailId, int receivedQuantity)> receivedItems,
            CancellationToken cancellationToken = default)
        {
            if (receivedItems is null)
            {
                throw new ArgumentNullException(nameof(receivedItems));
            }

            var requested = receivedItems.ToList();
            if (requested.Count == 0)
            {
                throw new ValidationException("Enter at least one cumulative returned quantity.");
            }
            if (requested.Any(item => item.detailId <= 0) || requested.Select(item => item.detailId).Distinct().Count() != requested.Count)
            {
                throw new ValidationException("Return receipt lines must have unique, valid detail IDs.");
            }

            var actor = GetRequiredActor();
            return await ExecuteInTransactionAsync(async () =>
            {
                var returnOrder = await GetReturnForUpdateAsync(returnId, cancellationToken).ConfigureAwait(false);
                if (IsStatus(returnOrder.Status, CancelledStatus))
                {
                    throw new ValidationException("A cancelled supplier return cannot be received.");
                }
                if (!IsStatus(returnOrder.Status, ActiveStatus)
                    && !IsStatus(returnOrder.Status, PartiallyReceivedStatus)
                    && !IsStatus(returnOrder.Status, ReceivedStatus))
                {
                    throw new ValidationException($"Supplier return status '{returnOrder.Status}' cannot be received.");
                }

                var purchase = await GetPurchaseForUpdateAsync(returnOrder.PurchaseId, cancellationToken).ConfigureAwait(false);
                var sourceLines = await _purchaseDetailRepo
                    .GetByPurchaseIdForUpdateAsync(purchase.Id, cancellationToken)
                    .ConfigureAwait(false);
                var returnDetails = await GetReturnDetailsForUpdateAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
                if (returnDetails.Count == 0)
                {
                    throw new ValidationException("A supplier return without active detail lines cannot be received.");
                }

                var detailsById = returnDetails.ToDictionary(detail => detail.Id);
                foreach (var item in requested)
                {
                    if (!detailsById.ContainsKey(item.detailId))
                    {
                        throw new ValidationException($"Return detail {item.detailId} is not an active line on supplier return {returnOrder.Id}.");
                    }
                }

                var sourceById = BuildSourceLinesById(sourceLines);
                var sourceByProduct = BuildSourceLinesByProduct(sourceById);
                var reservationsBySourceLine = await GetReservedQuantitiesAsync(
                        purchase.Id, sourceLines, returnOrder.Id, cancellationToken)
                    .ConfigureAwait(false);
                var sourceByReturnDetailId = ValidateExistingReturnAgainstSource(
                    returnDetails, sourceById, sourceByProduct, reservationsBySourceLine);

                var changes = new List<ReceiptChange>();
                foreach (var item in requested)
                {
                    var detail = detailsById[item.detailId];
                    if (item.receivedQuantity < detail.ReceivedQuantity)
                    {
                        throw new ValidationException("Cumulative returned quantities cannot be reduced after receipt.");
                    }
                    if (item.receivedQuantity < 0 || item.receivedQuantity > detail.Quantity)
                    {
                        throw new ValidationException($"Received quantity for return detail {detail.Id} must be between {detail.ReceivedQuantity} and {detail.Quantity}.");
                    }

                    var delta = item.receivedQuantity - detail.ReceivedQuantity;
                    if (delta > 0)
                    {
                        var source = sourceByReturnDetailId[detail.Id];
                        changes.Add(new ReceiptChange(detail, source, item.receivedQuantity, delta));
                    }
                }

                if (changes.Count == 0)
                {
                    var calculatedStatus = CalculateStatus(returnDetails);
                    if (string.Equals(returnOrder.Status, calculatedStatus, StringComparison.OrdinalIgnoreCase))
                    {
                        return returnOrder; // Exact replay: no stock, audit, or movement writes.
                    }
                }

                var oldSnapshot = HeaderAuditSnapshot(returnOrder, returnDetails);
                // A stable product order prevents cross-document deadlocks when concurrent returns
                // contain multiple products. Deltas are computed from persisted cumulative quantities.
                foreach (var change in changes
                    .OrderBy(change => change.SourceLine.ProductId)
                    .ThenBy(change => change.SourceLine.Id))
                {
                    var decremented = await _productRepo.TryDecrementStockAsync(
                        change.Detail.ProductId,
                        change.Delta,
                        actor.UserId,
                        $"PurchaseReturn {returnOrder.ReturnNo} receipt",
                        cancellationToken).ConfigureAwait(false);
                    if (!decremented)
                    {
                        throw new ValidationException(
                            $"Product {change.Detail.ProductId} is missing or has insufficient stock for the supplier return receipt.");
                    }

                    change.Detail.ReceivedQuantity = change.TargetQuantity;
                    change.Detail.UpdatedBy = actor.UserId;
                    change.Detail.UpdatedAt = DateTime.UtcNow;
                    await _detailRepo.UpdateAsync(change.Detail, cancellationToken).ConfigureAwait(false);
                    await _stockMovementService.AddPurchaseReturnIssueMovementAsync(
                        returnOrder,
                        change.SourceLine.Id,
                        change.SourceLine.ProductId,
                        change.Delta,
                        change.SourceLine.UnitPrice,
                        purchase.LocationId,
                        actor.UserId,
                        cancellationToken).ConfigureAwait(false);
                }

                var statusAfterReceipt = CalculateStatus(returnDetails);
                var hasMutation = changes.Count > 0
                    || !string.Equals(returnOrder.Status, statusAfterReceipt, StringComparison.OrdinalIgnoreCase);
                if (hasMutation)
                {
                    returnOrder.Status = statusAfterReceipt;
                    returnOrder.UpdatedBy = actor.UserId;
                    returnOrder.UpdatedAt = DateTime.UtcNow;
                    await _repo.UpdateAsync(returnOrder, cancellationToken).ConfigureAwait(false);
                    await _auditService.LogRequiredAsync(
                        nameof(PurchaseReturn),
                        returnOrder.Id,
                        "Receive",
                        oldSnapshot,
                        HeaderAuditSnapshot(returnOrder, returnDetails),
                        actor.UserId,
                        actor.UserName,
                        $"Received supplier return {returnOrder.ReturnNo}",
                        cancellationToken).ConfigureAwait(false);
                }

                returnOrder.PurchaseReturnDetails = returnDetails;
                return returnOrder;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<PurchaseReturn> CancelPurchaseReturnAsync(
            int returnId,
            CancellationToken cancellationToken = default)
        {
            var actor = GetRequiredActor();
            return await ExecuteInTransactionAsync(async () =>
            {
                var returnOrder = await GetReturnForUpdateAsync(returnId, cancellationToken).ConfigureAwait(false);
                var purchase = await GetPurchaseForUpdateAsync(returnOrder.PurchaseId, cancellationToken).ConfigureAwait(false);
                _ = purchase;
                var details = await GetReturnDetailsForUpdateAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
                if (IsStatus(returnOrder.Status, CancelledStatus))
                {
                    return returnOrder;
                }
                EnsureEditableWithoutReceipt(returnOrder);
                EnsureNoPostedReceipt(returnOrder, details);

                var oldSnapshot = HeaderAuditSnapshot(returnOrder, details);
                returnOrder.Status = CancelledStatus;
                returnOrder.UpdatedBy = actor.UserId;
                returnOrder.UpdatedAt = DateTime.UtcNow;
                await _repo.UpdateAsync(returnOrder, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(PurchaseReturn),
                    returnOrder.Id,
                    "Cancel",
                    oldSnapshot,
                    HeaderAuditSnapshot(returnOrder, details),
                    actor.UserId,
                    actor.UserName,
                    $"Cancelled supplier return {returnOrder.ReturnNo}",
                    cancellationToken).ConfigureAwait(false);
                return returnOrder;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var actor = GetRequiredActor();
            await ExecuteInTransactionAsync(async () =>
            {
                var returnOrder = await GetReturnForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
                _ = await GetPurchaseForUpdateAsync(returnOrder.PurchaseId, cancellationToken).ConfigureAwait(false);
                var details = await GetReturnDetailsForUpdateAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
                EnsureEditableWithoutReceipt(returnOrder);
                EnsureNoPostedReceipt(returnOrder, details);

                var oldSnapshot = HeaderAuditSnapshot(returnOrder, details);
                foreach (var detail in details)
                {
                    await _detailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
                }
                await _repo.DeleteAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(PurchaseReturn),
                    returnOrder.Id,
                    "Delete",
                    oldSnapshot,
                    null,
                    actor.UserId,
                    actor.UserName,
                    $"Deleted unreceived supplier return {returnOrder.ReturnNo}",
                    cancellationToken).ConfigureAwait(false);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }

        public async Task<int> GetAvailableStockAsync(int productId, CancellationToken cancellationToken = default)
        {
            if (productId <= 0)
            {
                return 0;
            }

            var product = await _productRepo.GetByIdAsync(productId, cancellationToken).ConfigureAwait(false);
            return product?.StockQuantity ?? 0;
        }

        public async Task<bool> HasSufficientStockAsync(int productId, int quantity, CancellationToken cancellationToken = default)
        {
            if (quantity <= 0)
            {
                return false;
            }

            return await GetAvailableStockAsync(productId, cancellationToken).ConfigureAwait(false) >= quantity;
        }

        private async Task<Purchase> GetPurchaseForUpdateAsync(int purchaseId, CancellationToken cancellationToken)
        {
            if (purchaseId <= 0)
            {
                throw new ValidationException("A source purchase is required for a supplier return.");
            }

            var purchase = await _purchaseRepo.GetByIdForUpdateAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            return purchase ?? throw new ValidationException($"Source purchase {purchaseId} was not found.");
        }

        private async Task<PurchaseReturn> GetReturnForUpdateAsync(int returnId, CancellationToken cancellationToken)
        {
            if (returnId <= 0)
            {
                throw new ValidationException("A valid supplier return is required.");
            }

            var returnOrder = await _repo.GetByIdForUpdateAsync(returnId, cancellationToken).ConfigureAwait(false);
            return returnOrder ?? throw new ValidationException($"Supplier return {returnId} was not found.");
        }

        private async Task<List<PurchaseReturnDetail>> GetReturnDetailsForUpdateAsync(
            int returnId,
            CancellationToken cancellationToken)
        {
            var details = await _detailRepo.GetByPurchaseReturnIdForUpdateAsync(returnId, cancellationToken).ConfigureAwait(false);
            return details.ToList();
        }

        private async Task<Dictionary<int, ReturnReservation>> GetReservedQuantitiesAsync(
            int purchaseId,
            IReadOnlyList<PurchaseDetail> sourceLines,
            int? excludeReturnId,
            CancellationToken cancellationToken)
        {
            var headers = await _repo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var includedReturnIds = headers
                .Where(header => header.PurchaseId == purchaseId
                    && header.Id != excludeReturnId
                    && !IsStatus(header.Status, CancelledStatus))
                .Select(header => header.Id)
                .ToHashSet();

            if (includedReturnIds.Count == 0)
            {
                return new Dictionary<int, ReturnReservation>();
            }

            var allDetails = await _detailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var sourceById = BuildSourceLinesById(sourceLines);
            var sourceByProduct = BuildSourceLinesByProduct(sourceById);
            var reservations = new Dictionary<int, ReturnReservation>();
            foreach (var detail in allDetails.Where(detail => includedReturnIds.Contains(detail.PurchaseReturnId)))
            {
                var source = ResolveSourceLine(detail, sourceById, sourceByProduct);
                reservations.TryGetValue(source.Id, out var reservation);
                reservations[source.Id] = new ReturnReservation(
                    (reservation?.Quantity ?? 0) + Math.Max(0, detail.Quantity),
                    (reservation?.LineTotal ?? 0m) + detail.LineTotal);
            }

            return reservations;
        }

        private static List<PurchaseReturnDetail> NormalizeRequestedDetails(
            IReadOnlyList<PurchaseReturnDetail> requestedDetails,
            IReadOnlyList<PurchaseDetail> sourceLines,
            IReadOnlyDictionary<int, ReturnReservation> reservations)
        {
            if (requestedDetails.Count == 0)
            {
                throw new ValidationException("A supplier return must contain at least one line.");
            }

            var sourceById = BuildSourceLinesById(sourceLines);
            var sourceByProduct = BuildSourceLinesByProduct(sourceById);
            var usedSourceLineIds = new HashSet<int>();

            var normalized = new List<PurchaseReturnDetail>(requestedDetails.Count);
            foreach (var requested in requestedDetails)
            {
                if (requested.ProductId <= 0 || requested.Quantity <= 0)
                {
                    throw new ValidationException("Each supplier return line must have a valid product and a positive quantity.");
                }
                var source = ResolveSourceLine(requested, sourceById, sourceByProduct);
                if (!usedSourceLineIds.Add(source.Id))
                {
                    throw new ValidationException($"Source purchase line {source.Id} can appear only once on a supplier return.");
                }
                if (source.ReceivedQuantity <= 0)
                {
                    throw new ValidationException($"Product {requested.ProductId} has no quantity received on the source purchase.");
                }
                if (source.UnitPrice < 0m || source.Quantity <= 0 || source.ReceivedQuantity > source.Quantity || source.LineTotal < 0m)
                {
                    throw new ValidationException($"Source purchase line for product {requested.ProductId} has an invalid quantity or line valuation.");
                }

                reservations.TryGetValue(source.Id, out var reservation);
                var alreadyReservedQuantity = reservation?.Quantity ?? 0;
                var alreadyReservedLineTotal = reservation?.LineTotal ?? 0m;
                if (alreadyReservedQuantity + requested.Quantity > source.ReceivedQuantity)
                {
                    throw new ValidationException(
                        $"Return quantity for source purchase line {source.Id} exceeds the received quantity remaining after other returns.");
                }
                if (alreadyReservedLineTotal < 0m || alreadyReservedLineTotal > source.LineTotal)
                {
                    throw new ValidationException(
                        $"Existing returns exceed the stored line value for source purchase line {source.Id}.");
                }

                var unitPrice = decimal.Round(source.UnitPrice, 2, MidpointRounding.ToEven);
                var cumulativeQuantity = alreadyReservedQuantity + requested.Quantity;
                // Allocate only the stored source-detail value. Purchase-header discounts and taxes
                // are separate and are not allocated to return lines by the current policy.
                var cumulativeLineTotal = cumulativeQuantity == source.Quantity
                    ? source.LineTotal
                    : decimal.Round(
                        source.LineTotal * cumulativeQuantity / source.Quantity,
                        2,
                        MidpointRounding.ToEven);
                var lineTotal = cumulativeLineTotal - alreadyReservedLineTotal;
                if (lineTotal < 0m)
                {
                    throw new ValidationException(
                        $"Existing return values leave no nonnegative allocation for source purchase line {source.Id}.");
                }

                normalized.Add(new PurchaseReturnDetail
                {
                    PurchaseDetailId = source.Id,
                    ProductId = requested.ProductId,
                    Quantity = requested.Quantity,
                    ReceivedQuantity = 0,
                    UnitPrice = unitPrice,
                    LineTotal = lineTotal,
                    Notes = requested.Notes
                });
            }

            return normalized;
        }

        private static Dictionary<int, PurchaseDetail> BuildSourceLinesById(IReadOnlyList<PurchaseDetail> sourceLines)
        {
            return sourceLines
                .Where(line => !line.IsDeleted)
                .ToDictionary(line => line.Id);
        }

        private static Dictionary<int, IReadOnlyList<PurchaseDetail>> BuildSourceLinesByProduct(
            IReadOnlyDictionary<int, PurchaseDetail> sourceLinesById)
        {
            return sourceLinesById.Values
                .GroupBy(line => line.ProductId)
                .ToDictionary(
                    group => group.Key,
                    group => (IReadOnlyList<PurchaseDetail>)group.OrderBy(line => line.Id).ToArray());
        }

        private static PurchaseDetail ResolveSourceLine(
            PurchaseReturnDetail returnDetail,
            IReadOnlyDictionary<int, PurchaseDetail> sourceLinesById,
            IReadOnlyDictionary<int, IReadOnlyList<PurchaseDetail>> sourceLinesByProduct)
        {
            if (returnDetail.PurchaseDetailId is int sourceLineId)
            {
                if (sourceLineId <= 0 || !sourceLinesById.TryGetValue(sourceLineId, out var exactSource))
                {
                    throw new ValidationException(
                        $"Supplier return detail {returnDetail.Id} references a source purchase line that is not active on its source purchase.");
                }
                if (exactSource.ProductId != returnDetail.ProductId)
                {
                    throw new ValidationException(
                        $"Supplier return detail {returnDetail.Id} product does not match source purchase line {sourceLineId}.");
                }

                return exactSource;
            }

            if (!sourceLinesByProduct.TryGetValue(returnDetail.ProductId, out var matchingLines) || matchingLines.Count == 0)
            {
                throw new ValidationException(
                    $"Product {returnDetail.ProductId} does not map to an active source purchase line.");
            }
            if (matchingLines.Count > 1)
            {
                throw new ValidationException(
                    $"Source purchase has multiple lines for product {returnDetail.ProductId}; exact source purchase-line attribution is required.");
            }

            return matchingLines[0];
        }

        private static Dictionary<int, PurchaseDetail> ValidateExistingReturnAgainstSource(
            IReadOnlyList<PurchaseReturnDetail> currentDetails,
            IReadOnlyDictionary<int, PurchaseDetail> sourceLinesById,
            IReadOnlyDictionary<int, IReadOnlyList<PurchaseDetail>> sourceLinesByProduct,
            IReadOnlyDictionary<int, ReturnReservation> otherReservations)
        {
            var sourceByReturnDetailId = new Dictionary<int, PurchaseDetail>();
            var usedSourceLineIds = new HashSet<int>();

            foreach (var detail in currentDetails)
            {
                if (detail.Quantity <= 0 || detail.ReceivedQuantity < 0 || detail.ReceivedQuantity > detail.Quantity)
                {
                    throw new ValidationException($"Supplier return detail {detail.Id} contains an invalid planned or received quantity.");
                }
                var source = ResolveSourceLine(detail, sourceLinesById, sourceLinesByProduct);
                if (!usedSourceLineIds.Add(source.Id))
                {
                    throw new ValidationException(
                        $"Supplier return has multiple detail rows for source purchase line {source.Id}; receipt cannot be safely attributed.");
                }
                if (source.ReceivedQuantity <= 0 || source.UnitPrice < 0m)
                {
                    throw new ValidationException($"Supplier return detail {detail.Id} cannot be matched to an eligible received purchase line.");
                }

                otherReservations.TryGetValue(source.Id, out var reservation);
                var reservedByOthers = reservation?.Quantity ?? 0;
                if (reservedByOthers + detail.Quantity > source.ReceivedQuantity)
                {
                    throw new ValidationException($"Supplier return detail {detail.Id} exceeds the remaining received quantity on its source purchase line.");
                }

                sourceByReturnDetailId.Add(detail.Id, source);
            }

            return sourceByReturnDetailId;
        }

        private static string CalculateStatus(IReadOnlyList<PurchaseReturnDetail> details)
        {
            if (details.All(detail => detail.ReceivedQuantity >= detail.Quantity))
            {
                return ReceivedStatus;
            }
            return details.Any(detail => detail.ReceivedQuantity > 0)
                ? PartiallyReceivedStatus
                : ActiveStatus;
        }

        private static void EnsureEditableWithoutReceipt(PurchaseReturn returnOrder)
        {
            if (!IsStatus(returnOrder.Status, ActiveStatus))
            {
                throw new ValidationException($"Supplier return status '{returnOrder.Status}' cannot be edited or deleted.");
            }
        }

        private static void EnsureNoPostedReceipt(
            PurchaseReturn returnOrder,
            IReadOnlyList<PurchaseReturnDetail> details)
        {
            if (details.Any(detail => detail.ReceivedQuantity > 0)
                || IsStatus(returnOrder.Status, PartiallyReceivedStatus)
                || IsStatus(returnOrder.Status, ReceivedStatus))
            {
                throw new ValidationException(
                    "A supplier return with a posted stock movement cannot be edited, deleted or cancelled; use a supported reversal workflow instead.");
            }
        }

        private static void EnsureSupplierMatches(int suppliedSupplierId, int purchaseSupplierId)
        {
            if (suppliedSupplierId > 0 && suppliedSupplierId != purchaseSupplierId)
            {
                throw new ValidationException("The supplier must match the selected source purchase.");
            }
        }

        private static IReadOnlyList<PurchaseReturnDetail> MaterializeDetails(IEnumerable<PurchaseReturnDetail> details)
        {
            ArgumentNullException.ThrowIfNull(details);
            return details.ToList();
        }

        private static bool IsStatus(string? actual, string expected)
            => string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

        private static object HeaderAuditSnapshot(PurchaseReturn header, IReadOnlyList<PurchaseReturnDetail> details)
            => new
            {
                header.Id,
                header.ReturnNo,
                header.PurchaseId,
                header.SupplierId,
                header.ReturnDate,
                header.TotalAmount,
                header.Status,
                LineCount = details.Count,
                PlannedQuantity = details.Sum(detail => detail.Quantity),
                ReceivedQuantity = details.Sum(detail => detail.ReceivedQuantity),
                Lines = details
                    .OrderBy(detail => detail.Id)
                    .Select(detail => new
                    {
                        DetailId = detail.Id,
                        detail.PurchaseDetailId,
                        detail.ProductId,
                        PlannedQuantity = detail.Quantity,
                        detail.ReceivedQuantity,
                        detail.UnitPrice,
                        detail.LineTotal
                    })
                    .ToArray()
            };

        private Actor GetRequiredActor()
        {
            var user = _userSession.CurrentUser;
            if (!_userSession.IsAuthenticated || user is null || user.Id <= 0)
            {
                throw new UnauthorizedAccessException("An authenticated user is required to change supplier returns.");
            }
            if (!_userSession.HasRole("Admin") && !_userSession.HasRole("Manager"))
            {
                throw new UnauthorizedAccessException("Only Admin or Manager users may change supplier returns.");
            }

            return new Actor(user.Id, user.Username ?? string.Empty);
        }

        private async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> operation, CancellationToken cancellationToken)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var result = await operation().ConfigureAwait(false);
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

        private sealed record ReturnReservation(int Quantity, decimal LineTotal);
        private sealed record Actor(int UserId, string UserName);
        private sealed record ReceiptChange(PurchaseReturnDetail Detail, PurchaseDetail SourceLine, int TargetQuantity, int Delta);
    }
}
