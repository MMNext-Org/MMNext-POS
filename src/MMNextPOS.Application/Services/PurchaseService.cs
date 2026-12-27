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
        private readonly IPurchaseReturnRepository _returnRepo;
        private readonly IPurchaseReturnDetailRepository _returnDetailRepo;
        private readonly IProductRepository _productRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly IStockMovementService _stockMovementService;
        private readonly IInvoiceNumberGenerator _invoiceNumberGenerator;
        private readonly IOutstandingService _outstandingService;
        private readonly IPaymentService _paymentService;
        private readonly IProductLocationStockRepository? _locationStockRepo;

        public PurchaseService(
            IPurchaseRepository repo,
            IPurchaseDetailRepository detailRepo,
            IPurchaseReturnRepository returnRepo,
            IPurchaseReturnDetailRepository returnDetailRepo,
            IProductRepository productRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            IStockMovementService stockMovementService,
            IInvoiceNumberGenerator invoiceNumberGenerator,
            IOutstandingService outstandingService,
            IPaymentService paymentService,
            IProductLocationStockRepository? locationStockRepo = null)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _detailRepo = detailRepo ?? throw new ArgumentNullException(nameof(detailRepo));
            _returnRepo = returnRepo ?? throw new ArgumentNullException(nameof(returnRepo));
            _returnDetailRepo = returnDetailRepo ?? throw new ArgumentNullException(nameof(returnDetailRepo));
            _productRepo = productRepo ?? throw new ArgumentNullException(nameof(productRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _stockMovementService = stockMovementService ?? throw new ArgumentNullException(nameof(stockMovementService));
            _invoiceNumberGenerator = invoiceNumberGenerator ?? throw new ArgumentNullException(nameof(invoiceNumberGenerator));
            _outstandingService = outstandingService ?? throw new ArgumentNullException(nameof(outstandingService));
            _paymentService = paymentService ?? throw new ArgumentNullException(nameof(paymentService));
            _locationStockRepo = locationStockRepo;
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

        public async Task<Purchase> AddAsync(Purchase purchase, CancellationToken cancellationToken = default)
        {
            var result = await _repo.AddAsync(purchase, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(Purchase), result.Id, "Create", null, result, 1, "System", $"Created purchase {result.InvoiceNo}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateAsync(Purchase purchase, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(purchase.Id, cancellationToken).ConfigureAwait(false);
            await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(Purchase), purchase.Id, "Update", existing, purchase, 1, "System", $"Updated purchase {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(Purchase), id, "Delete", existing, null, 1, "System", $"Deleted purchase {existing?.InvoiceNo ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

        // Purchase Details
        public async Task<IReadOnlyList<PurchaseDetail>> GetPurchaseDetailsAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            var all = await _detailRepo.GetAllAsync(cancellationToken);
            return all.Where(d => d.PurchaseId == purchaseId).ToList();
        }

        public async Task<PurchaseDetail> AddPurchaseDetailAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            var result = await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(PurchaseDetail), result.Id, "Create", null, result, 1, "System", $"Created purchase detail", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdatePurchaseDetailAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            var existing = await _detailRepo.GetByIdAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            await _detailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(PurchaseDetail), detail.Id, "Update", existing, detail, 1, "System", $"Updated purchase detail", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeletePurchaseDetailAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _detailRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _detailRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(PurchaseDetail), id, "Delete", existing, null, 1, "System", $"Deleted purchase detail {existing?.Id ?? id}", cancellationToken).ConfigureAwait(false);
        }

        // Purchase with details
        public async Task<Purchase> CreatePurchaseWithDetailsAsync(Purchase purchase, IEnumerable<PurchaseDetail> details, CancellationToken cancellationToken = default)
        {
            if (purchase == null) throw new ArgumentNullException(nameof(purchase));
            if (details == null) throw new ArgumentNullException(nameof(details));

            var detailList = details as IList<PurchaseDetail> ?? details.ToList();
            if (detailList.Count == 0)
            {
                throw new ValidationException("A purchase must have at least one line item.");
            }

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                // 1) Aggregate duplicate lines (ProductId → sum Quantity, last UnitPrice wins).
                var aggregated = AggregateDuplicateLines(detailList);

                // 2) Round money per line and derive the header breakdown. Header-level
                //    discount/tax are applied on top of the line sums, and all validation is
                //    done before stock is touched.
                var headerDiscount = purchase.DiscountAmount;
                var headerTax = purchase.TaxAmount;
                if (headerDiscount < 0m) throw new ValidationException("Purchase discount amount must be non-negative.");
                if (headerTax < 0m) throw new ValidationException("Purchase tax amount must be non-negative.");

                var rounded = RoundLines(aggregated);

                var lineSubTotal = rounded.Sum(l => Math.Round(l.UnitPrice * l.Quantity, 2, MidpointRounding.ToEven));
                var lineDiscount = rounded.Sum(l => l.DiscountAmount);
                var lineTax = rounded.Sum(l => l.TaxAmount);
                var lineNet = rounded.Sum(l => l.LineTotal);

                if (headerDiscount > lineNet)
                {
                    throw new ValidationException(
                        $"Purchase discount amount ({headerDiscount:C2}) cannot exceed the purchase net amount ({lineNet:C2}).");
                }

                var netAmount = Math.Round(lineNet - headerDiscount + headerTax, 2, MidpointRounding.ToEven);
                if (netAmount < 0m)
                {
                    throw new ValidationException("Purchase net amount cannot be negative.");
                }

                if (purchase.PaidAmount < 0m)
                {
                    throw new ValidationException("Paid amount must be non-negative.");
                }

                purchase.TotalAmount = Math.Round(lineSubTotal, 2, MidpointRounding.ToEven);
                purchase.DiscountAmount = Math.Round(lineDiscount + headerDiscount, 2, MidpointRounding.ToEven);
                purchase.TaxAmount = Math.Round(lineTax + headerTax, 2, MidpointRounding.ToEven);
                purchase.NetAmount = netAmount;

                // Only the unpaid portion becomes a payable. A cash purchase therefore leaves
                // zero open AP (audit finding F-02). Any excess paid is a supplier prepayment
                // (negative AP), not a payable.
                var openPayable = Math.Round(Math.Max(0m, netAmount - purchase.PaidAmount), 2, MidpointRounding.ToEven);
                var supplierCredit = Math.Round(Math.Max(0m, purchase.PaidAmount - netAmount), 2, MidpointRounding.ToEven);

                if (purchase.PurchaseDate == default) purchase.PurchaseDate = DateTime.UtcNow;
                // Creation with details is a goods receipt: stock is increased below, so the
                // purchase and its lines are already fully received. This prevents a later
                // ReceivePurchaseAsync call from incrementing the same stock again (F-02b).
                purchase.Status = "Received";

                // 3) Atomic stock increase per line. TryIncrementStockAsync returns
                //    false only when the product does not exist; there is no
                //    "insufficient stock" failure mode for purchases.
                foreach (var d in rounded)
                {
                    await LocationStockHelper.AdjustInboundAsync(
                        _locationStockRepo, d.ProductId, purchase.LocationId, d.Quantity, cancellationToken)
                        .ConfigureAwait(false);
                    var ok = await _productRepo.TryIncrementStockAsync(d.ProductId, d.Quantity, 1, "Purchase", cancellationToken).ConfigureAwait(false);
                    if (!ok)
                    {
                        throw new ValidationException($"Product {d.ProductId} not found.");
                    }
                }

                // 4) Persist purchase header + details. Each line is marked as fully
                //    received because the stock was incremented above.
                var created = await _repo.AddAsync(purchase, cancellationToken).ConfigureAwait(false);
                foreach (var d in rounded)
                {
                    d.PurchaseId = created.Id;
                    d.ReceivedQuantity = d.Quantity;
                    d.LineTotal = Math.Round(d.Quantity * d.UnitPrice - d.DiscountAmount + d.TaxAmount, 2, MidpointRounding.ToEven);
                    await _detailRepo.AddAsync(d, cancellationToken).ConfigureAwait(false);
                }

                // 5) Stock movement header + one detail per purchase line.
                await _stockMovementService.AddPurchaseMovementAsync(created, (IReadOnlyList<PurchaseDetail>)rounded, createdByUserId: null, cancellationToken).ConfigureAwait(false);

                // 6) Auto-generated purchase-order number (PUR-YYYY-NNNNNN) on a
                //    separate sequence from invoices.
                var poNo = await _invoiceNumberGenerator.NextAsync("PUR", cancellationToken).ConfigureAwait(false);
                created.InvoiceNo = poNo;
                await _repo.UpdateAsync(created, cancellationToken).ConfigureAwait(false);

                // 7) Supplier payable for the UNPAID portion only.
                //    SupplierOutstanding uses CreditAmount for "amount owed to supplier"
                //    (opposite of CustomerOutstanding's AR convention).
                if (created.SupplierId > 0 && openPayable > 0m)
                {
                    await _outstandingService.AddSupplierOutstandingAsync(new SupplierOutstanding
                    {
                        SupplierId = created.SupplierId,
                        PurchaseId = created.Id,
                        TransactionDate = created.PurchaseDate,
                        DebitAmount = 0m,
                        CreditAmount = openPayable,
                        Balance = openPayable,
                        Description = $"Auto from purchase {poNo} (unpaid {openPayable:C2})",
                        Status = "Open"
                    }, cancellationToken).ConfigureAwait(false);
                }

                // 7b) Supplier prepayment when the paid amount exceeds the net amount.
                if (created.SupplierId > 0 && supplierCredit > 0m)
                {
                    await _outstandingService.AddSupplierOutstandingAsync(new SupplierOutstanding
                    {
                        SupplierId = created.SupplierId,
                        PurchaseId = created.Id,
                        TransactionDate = created.PurchaseDate,
                        DebitAmount = supplierCredit,
                        CreditAmount = 0m,
                        Balance = -supplierCredit,
                        Description = $"Prepayment on purchase {poNo} (overpaid {supplierCredit:C2})",
                        Status = "Credit"
                    }, cancellationToken).ConfigureAwait(false);
                }

                // 8) Audit INSIDE the transaction.
                await _auditService.LogAsync(
                    entityName: nameof(Purchase),
                    entityId: created.Id,
                    action: "Create",
                    oldValues: null,
                    newValues: new
                    {
                        PurchaseId = created.Id,
                        PurchaseOrderNo = poNo,
                        SupplierId = created.SupplierId,
                        SubTotal = created.TotalAmount,
                        DiscountAmount = created.DiscountAmount,
                        TaxAmount = created.TaxAmount,
                        NetAmount = created.NetAmount,
                        PaidAmount = created.PaidAmount,
                        OpenPayable = openPayable,
                        SupplierCredit = supplierCredit,
                        LineCount = rounded.Count
                    },
                    userId: null,
                    userName: null,
                    description: $"Purchase {poNo} posted: {rounded.Count} lines, net {created.NetAmount:C2}, paid {created.PaidAmount:C2}, unpaid {openPayable:C2}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                // 9) Payment record for the amount actually paid. A credit purchase posts
                //    no payment; only its payable is recorded. Previously the service posted
                //    a full payment and a full payable for the same purchase (F-02).
                if (created.PaidAmount > 0m && created.SupplierId > 0)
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
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<Purchase> UpdatePurchaseWithDetailsAsync(Purchase purchase, IEnumerable<PurchaseDetail> details, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(purchase.Id, cancellationToken).ConfigureAwait(false);
            await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

            var existingDetails = await _detailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var purchaseDetails = existingDetails.Where(d => d.PurchaseId == purchase.Id).ToList();
            foreach (var detail in purchaseDetails)
            {
                await _detailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            }

            foreach (var detail in details)
            {
                detail.PurchaseId = purchase.Id;
                await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(Purchase), purchase.Id, "Update", null, purchase, 1, "System", $"Updated purchase {purchase.InvoiceNo} with details", cancellationToken).ConfigureAwait(false);
            return purchase;
        }

        // Purchase lifecycle
        public async Task<Purchase> ReceivePurchaseAsync(int purchaseId, int receivedByUserId, IEnumerable<(int detailId, int receivedQuantity)> receivedItems, CancellationToken cancellationToken = default)
        {
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var purchase = await _repo.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
                if (purchase == null)
                    throw new KeyNotFoundException($"Purchase {purchaseId} not found");

                if (purchase.Status == "Received" || purchase.Status == "Cancelled")
                    throw new InvalidOperationException($"Cannot receive purchase with status {purchase.Status}");

                var details = (await _detailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false))
                    .Where(d => d.PurchaseId == purchaseId).ToList();

                // Receiving is delta-based and idempotent: posting the same received
                // quantity twice must never increment stock twice (F-02b).
                var receivedNow = new List<PurchaseDetail>();
                foreach (var item in receivedItems)
                {
                    var detail = details.FirstOrDefault(d => d.Id == item.detailId);
                    if (detail == null) continue;

                    if (item.receivedQuantity < detail.ReceivedQuantity)
                    {
                        throw new ValidationException(
                            $"Received quantity for line {detail.Id} cannot decrease ({detail.ReceivedQuantity} → {item.receivedQuantity}).");
                    }
                    if (item.receivedQuantity > detail.Quantity)
                    {
                        throw new ValidationException(
                            $"Received quantity for line {detail.Id} cannot exceed the ordered quantity ({detail.Quantity}).");
                    }

                    var delta = item.receivedQuantity - detail.ReceivedQuantity;
                    if (delta == 0)
                    {
                        continue;
                    }

                    detail.ReceivedQuantity = item.receivedQuantity;
                    await _detailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);

                    // Atomic stock increase for the newly received quantity only.
                    var ok = await _productRepo.TryIncrementStockAsync(
                        detail.ProductId, delta, 1, $"Purchase Receive - {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);
                    if (!ok)
                    {
                        throw new ValidationException($"Product {detail.ProductId} not found.");
                    }

                    receivedNow.Add(new PurchaseDetail
                    {
                        Id = detail.Id,
                        PurchaseId = detail.PurchaseId,
                        ProductId = detail.ProductId,
                        Quantity = delta,
                        ReceivedQuantity = delta,
                        UnitPrice = detail.UnitPrice,
                        DiscountAmount = detail.DiscountAmount,
                        TaxAmount = detail.TaxAmount,
                        LineTotal = Math.Round(delta * detail.UnitPrice, 2, MidpointRounding.ToEven),
                        Notes = detail.Notes
                    });
                }

                purchase.Status = details.All(d => d.ReceivedQuantity >= d.Quantity) ? "Received" : "PartiallyReceived";

                await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

                // Stock movement + audit inside the transaction. Only the quantity
                // received in this call is posted, never the full ordered quantity.
                if (receivedNow.Count == 0)
                {
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                    return purchase;
                }

                await _stockMovementService.AddPurchaseMovementAsync(purchase, receivedNow, receivedByUserId, cancellationToken).ConfigureAwait(false);
                await _auditService.LogAsync(
                    entityName: nameof(Purchase),
                    entityId: purchase.Id,
                    action: "Receive",
                    oldValues: null,
                    newValues: purchase,
                    userId: null,
                    userName: null,
                    description: $"Received purchase {purchase.InvoiceNo}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return purchase;
            }
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<Purchase> HoldPurchaseAsync(int purchaseId, int userId, string? reason = null, CancellationToken cancellationToken = default)
        {
            var purchase = await _repo.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null)
                throw new KeyNotFoundException($"Purchase {purchaseId} not found");

            if (purchase.Status == "Received" || purchase.Status == "Cancelled")
                throw new InvalidOperationException($"Cannot hold purchase with status {purchase.Status}");

            purchase.Status = "Hold";
            await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

            await _auditService.LogAsync(nameof(Purchase), purchase.Id, "Hold", null, purchase, 1, "System", $"Held purchase {purchase.InvoiceNo}: {reason ?? "No reason provided"}", cancellationToken).ConfigureAwait(false);

            return purchase;
        }

        public async Task<Purchase> ReleasePurchaseAsync(int purchaseId, int userId, CancellationToken cancellationToken = default)
        {
            var purchase = await _repo.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null)
                throw new KeyNotFoundException($"Purchase {purchaseId} not found");

            if (purchase.Status != "Hold")
                throw new InvalidOperationException($"Cannot release purchase with status {purchase.Status}");

            purchase.Status = "Active";
            await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

            await _auditService.LogAsync(nameof(Purchase), purchase.Id, "Release", null, purchase, 1, "System", $"Released purchase {purchase.InvoiceNo}", cancellationToken).ConfigureAwait(false);

            return purchase;
        }

        public async Task<Purchase> CancelPurchaseAsync(int purchaseId, int userId, string? reason = null, CancellationToken cancellationToken = default)
        {
            var purchase = await _repo.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
            if (purchase == null)
                throw new KeyNotFoundException($"Purchase {purchaseId} not found");

            if (purchase.Status == "Received" || purchase.Status == "Cancelled")
                throw new InvalidOperationException($"Cannot cancel purchase with status {purchase.Status}");

            purchase.Status = "Cancelled";
            await _repo.UpdateAsync(purchase, cancellationToken).ConfigureAwait(false);

            await _auditService.LogAsync(nameof(Purchase), purchase.Id, "Cancel", null, purchase, 1, "System", $"Cancelled purchase {purchase.InvoiceNo}: {reason ?? "No reason provided"}", cancellationToken).ConfigureAwait(false);

            return purchase;
        }

        // Purchase Returns
        public async Task<PurchaseReturn?> GetPurchaseReturnByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return await _returnRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<PurchaseReturn>> GetPurchaseReturnsAsync(int? supplierId = null, string? status = null, CancellationToken cancellationToken = default)
        {
            var all = await _returnRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var result = all.AsQueryable();

            if (supplierId.HasValue)
                result = result.Where(r => r.SupplierId == supplierId.Value);
            if (!string.IsNullOrEmpty(status))
                result = result.Where(r => r.Status == status);

            return result.OrderByDescending(r => r.ReturnDate).ToList();
        }

        public async Task<PurchaseReturn> CreatePurchaseReturnAsync(PurchaseReturn returnOrder, IEnumerable<PurchaseReturnDetail> details, CancellationToken cancellationToken = default)
        {
            var result = await _returnRepo.AddAsync(returnOrder, cancellationToken).ConfigureAwait(false);

            foreach (var detail in details)
            {
                detail.PurchaseReturnId = result.Id;
                await _returnDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(PurchaseReturn), result.Id, "Create", null, returnOrder, 1, "System", $"Created purchase return {result.ReturnNo}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task<PurchaseReturn> UpdatePurchaseReturnAsync(PurchaseReturn returnOrder, IEnumerable<PurchaseReturnDetail> details, CancellationToken cancellationToken = default)
        {
            var existing = await _returnRepo.GetByIdAsync(returnOrder.Id, cancellationToken).ConfigureAwait(false);
            await _returnRepo.UpdateAsync(returnOrder, cancellationToken).ConfigureAwait(false);

            var existingDetails = await _returnDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var returnDetails = existingDetails.Where(d => d.PurchaseReturnId == returnOrder.Id).ToList();
            foreach (var detail in returnDetails)
            {
                await _returnDetailRepo.DeleteAsync(detail.Id, cancellationToken).ConfigureAwait(false);
            }

            foreach (var detail in details)
            {
                detail.PurchaseReturnId = returnOrder.Id;
                await _returnDetailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
            }

            await _auditService.LogAsync(nameof(PurchaseReturn), returnOrder.Id, "Update", null, returnOrder, 1, "System", $"Updated purchase return {returnOrder.ReturnNo}", cancellationToken).ConfigureAwait(false);
            return returnOrder;
        }

        public async Task<PurchaseReturn> ReceivePurchaseReturnAsync(int returnId, int receivedByUserId, IEnumerable<(int detailId, int receivedQuantity)> receivedItems, CancellationToken cancellationToken = default)
        {
            var returnOrder = await _returnRepo.GetByIdAsync(returnId, cancellationToken).ConfigureAwait(false);
            if (returnOrder == null)
                throw new KeyNotFoundException($"Purchase return {returnId} not found");

            if (returnOrder.Status == "Received" || returnOrder.Status == "Cancelled")
                throw new InvalidOperationException($"Cannot receive return with status {returnOrder.Status}");

            var details = await _returnDetailRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var returnDetails = details.Where(d => d.PurchaseReturnId == returnId).ToList();

            foreach (var item in receivedItems)
            {
                var detail = returnDetails.FirstOrDefault(d => d.Id == item.detailId);
                if (detail != null)
                {
                    detail.ReceivedQuantity = item.receivedQuantity;
                    await _returnDetailRepo.UpdateAsync(detail, cancellationToken).ConfigureAwait(false);

                    // Return stock to supplier (increase stock back)
                    await _productRepo.AdjustStockAsync(detail.ProductId, -item.receivedQuantity,
                        $"Purchase Return Receive - {returnOrder.ReturnNo}", 1, cancellationToken).ConfigureAwait(false);
                }
            }

            var allReceived = returnDetails.All(d => d.ReceivedQuantity >= d.Quantity);
            if (allReceived)
            {
                returnOrder.Status = "Received";
            }
            else
            {
                returnOrder.Status = "PartiallyReceived";
            }

            await _returnRepo.UpdateAsync(returnOrder, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(PurchaseReturn), returnOrder.Id, "Receive", null, returnOrder, 1, "System", $"Received purchase return {returnOrder.ReturnNo}", cancellationToken).ConfigureAwait(false);

            return returnOrder;
        }

        public async Task DeletePurchaseReturnAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _returnRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _returnRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(PurchaseReturn), id, "Delete", existing, null, 1, "System", $"Deleted purchase return {existing?.ReturnNo ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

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

        /// <summary>
        /// Combines repeated lines for the same product into one line. The
        /// last-seen UnitPrice wins, quantities and line money are summed, and
        /// line discounts/taxes are validated before aggregation.
        /// </summary>
        internal static IList<PurchaseDetail> AggregateDuplicateLines(IList<PurchaseDetail> input)
        {
            var byProduct = new Dictionary<int, PurchaseDetail>();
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
                    if (!string.IsNullOrWhiteSpace(d.Notes)) existing.Notes = d.Notes;
                }
                else
                {
                    byProduct[d.ProductId] = new PurchaseDetail
                    {
                        ProductId = d.ProductId,
                        Quantity = d.Quantity,
                        UnitPrice = d.UnitPrice,
                        DiscountAmount = d.DiscountAmount,
                        TaxAmount = d.TaxAmount,
                        Notes = d.Notes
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
                d.LineTotal = Math.Round(d.Quantity * d.UnitPrice - d.DiscountAmount + d.TaxAmount, 2, MidpointRounding.ToEven);
            }
            return input;
        }
    }
}
