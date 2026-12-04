using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class PaymentService : IPaymentService
    {
        private readonly IPaymentRepository _repo;
        private readonly IInvoiceRepository _invoiceRepo;
        private readonly ICustomerOutstandingRepository _outstandingRepo;
        private readonly ISaleRepository _saleRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;

        public PaymentService(
            IPaymentRepository repo,
            IInvoiceRepository invoiceRepo,
            ICustomerOutstandingRepository outstandingRepo,
            ISaleRepository saleRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _invoiceRepo = invoiceRepo ?? throw new ArgumentNullException(nameof(invoiceRepo));
            _outstandingRepo = outstandingRepo ?? throw new ArgumentNullException(nameof(outstandingRepo));
            _saleRepo = saleRepo ?? throw new ArgumentNullException(nameof(saleRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        public Task<Payment?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _repo.GetByIdAsync(id, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _repo.GetAllAsync(cancellationToken);
        }

        public Task<PagedResult<Payment>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default)
        {
            return _repo.GetPageAsync(page, pageSize, cancellationToken);
        }

        public async Task<Payment> AddAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            ValidatePayment(payment);

            if (payment.SaleId.HasValue)
            {
                return await ProcessPaymentAsync(payment, cancellationToken).ConfigureAwait(false);
            }

            return await CreatePaymentAsync(payment, cancellationToken).ConfigureAwait(false);
        }

        public async Task<Payment> AddInitialSalePaymentAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            ValidatePayment(payment);
            if (_unitOfWork.Transaction == null)
                throw new InvalidOperationException("Initial sale payments must be added inside the sale transaction.");
            if (!payment.SaleId.HasValue || payment.SaleId.Value <= 0 || !IsSettledStatus(payment.Status)
                || !string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)
                || payment.SupplierId.HasValue)
                throw new ValidationException("An initial sale payment must be linked to its sale and have a settled status.");

            // SalesService has already created the matching invoice and receivable
            // balances in this transaction; persist only the receipt row here.
            return await CreatePaymentAsync(payment, cancellationToken).ConfigureAwait(false);
        }

        public async Task UpdateAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            ValidatePayment(payment);

            // A sale-linked settlement must not perform an ordinary payment read in
            // this transaction scope before ProcessSalePaymentAsync locks the sale.
            if (payment.Id > 0 && payment.SaleId.HasValue && IsSettledStatus(payment.Status))
            {
                await ProcessPaymentAsync(payment, cancellationToken).ConfigureAwait(false);
                return;
            }

            var existing = await _repo.GetByIdAsync(payment.Id, cancellationToken).ConfigureAwait(false);
            if (existing == null)
                throw new ValidationException($"Payment {payment.Id} was not found.");
            if (IsImmutableStatus(existing.Status))
                throw new ValidationException("A cleared, completed, or reversed payment is immutable. Record a separate reversal instead.");
            if (!IsPendingStatus(existing.Status))
                throw new ValidationException("Only a pending payment can be edited.");
            if (IsReversedStatus(payment.Status))
                throw new ValidationException("A payment reversal must be recorded as a separate ledger entry.");

            if (existing.SaleId.HasValue || payment.SaleId.HasValue)
            {
                await ProcessPaymentAsync(payment, cancellationToken).ConfigureAwait(false);
                return;
            }

            await UpdatePaymentAsync(existing, payment, cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var ownsTransaction = _unitOfWork.Transaction == null;
            if (ownsTransaction)
                await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                var existing = await _repo.GetByIdForUpdateAsync(id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                    throw new ValidationException($"Payment {id} was not found.");
                if (IsImmutableStatus(existing.Status))
                    throw new ValidationException("A cleared, completed, or reversed payment is immutable. Record a separate reversal instead.");
                if (!IsPendingStatus(existing.Status))
                    throw new ValidationException("Only a pending payment can be deleted.");

                if (!await _repo.TryDeletePendingAsync(id, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException("The payment changed while it was being deleted. Reload it and retry.");

                await _auditService.LogRequiredAsync(
                    nameof(Payment), id, "Delete", existing, null, 1, "System",
                    $"Deleted payment {existing.PaymentNo}", cancellationToken).ConfigureAwait(false);

                if (ownsTransaction)
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                if (ownsTransaction || _unitOfWork.Transaction != null)
                {
                    try
                    {
                        await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception rollbackFailure)
                    {
                        failure.Data["RollbackFailure"] = rollbackFailure;
                    }
                }

                throw;
            }
        }

        // Payment by reference
        public Task<IReadOnlyList<Payment>> GetBySaleAsync(int saleId, CancellationToken cancellationToken = default)
        {
            return _repo.GetBySaleAsync(saleId, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetByPurchaseAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            return _repo.GetByPurchaseAsync(purchaseId, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetByCustomerAsync(int customerId, CancellationToken cancellationToken = default)
        {
            return _repo.GetByCustomerAsync(customerId, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetBySupplierAsync(int supplierId, CancellationToken cancellationToken = default)
        {
            return _repo.GetBySupplierAsync(supplierId, cancellationToken);
        }

        public Task<IReadOnlyList<Payment>> GetByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            return _repo.GetByDateRangeAsync(fromDate, toDate, cancellationToken);
        }

        public async Task<Payment> ProcessPaymentAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            if (payment == null) throw new ArgumentNullException(nameof(payment));
            ValidatePayment(payment);

            // Route known sale settlements directly so the sale locking read is the
            // first read made inside the posting transaction.
            if (payment.SaleId.HasValue && IsSettledStatus(payment.Status))
                return await ProcessSalePaymentAsync(payment, cancellationToken).ConfigureAwait(false);

            Payment? existing = null;
            if (payment.Id > 0)
            {
                existing = await _repo.GetByIdAsync(payment.Id, cancellationToken).ConfigureAwait(false);
                if (existing == null)
                    throw new ValidationException($"Payment {payment.Id} was not found.");
                if (IsImmutableStatus(existing.Status))
                    throw new ValidationException("A cleared, completed, or reversed payment is immutable. Record a separate reversal instead.");
            }

            if (IsReversedStatus(payment.Status))
                throw new ValidationException("A payment reversal must be recorded as a separate ledger entry.");

            var isSaleLinked = existing?.SaleId.HasValue == true || payment.SaleId.HasValue;
            if (isSaleLinked && IsSettledStatus(payment.Status))
            {
                if (!payment.SaleId.HasValue)
                    throw new ValidationException("A posted sale payment cannot be detached from its sale.");
                return await ProcessSalePaymentAsync(payment, cancellationToken).ConfigureAwait(false);
            }

            if (existing != null)
            {
                await UpdatePaymentAsync(existing, payment, cancellationToken).ConfigureAwait(false);
                return payment;
            }

            return await CreatePaymentAsync(payment, cancellationToken).ConfigureAwait(false);
        }

        private async Task<Payment> ProcessSalePaymentAsync(Payment payment, CancellationToken cancellationToken)
        {
            if (!payment.SaleId.HasValue || payment.SaleId.Value <= 0)
                throw new ValidationException("A valid sale is required for a sale-linked payment.");

            var ownsTransaction = _unitOfWork.Transaction == null;
            if (ownsTransaction)
                await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                // This must be the first read in the posting transaction. Under MySQL
                // repeatable-read, reading the payment first would establish a snapshot
                // before this serialization point. VoidSaleAsync takes this same lock.
                var sale = await _saleRepo.GetByIdForUpdateAsync(payment.SaleId.Value, cancellationToken).ConfigureAwait(false);
                if (sale == null)
                    throw new ValidationException($"Sale {payment.SaleId.Value} was not found.");

                // Lock/re-read the pending payment only after the sale lock. This keeps
                // lock order consistent (sale, then payment) and prevents a stale read
                // from being transitioned or written after another request posts it.
                Payment? existing = null;
                if (payment.Id > 0)
                {
                    existing = await _repo.GetByIdForUpdateAsync(payment.Id, cancellationToken).ConfigureAwait(false);
                    if (existing == null)
                        throw new ValidationException($"Payment {payment.Id} was not found.");
                    if (existing.UpdatedAt != payment.UpdatedAt)
                        throw new ValidationException("The payment has changed since it was loaded. Reload it before posting.");
                    if (IsImmutableStatus(existing.Status))
                        throw new ValidationException("A cleared, completed, or reversed payment is immutable. Record a separate reversal instead.");
                    if (!IsPendingStatus(existing.Status))
                        throw new ValidationException("Only a pending payment can be posted; create a new payment for a bounced or cancelled tender.");
                    if (existing.SaleId.HasValue && existing.SaleId.Value != payment.SaleId.Value)
                        throw new ValidationException("A pending payment cannot be moved to a different sale.");
                    if (string.IsNullOrWhiteSpace(payment.PaymentNo))
                        payment.PaymentNo = existing.PaymentNo;
                }

                if (!IsPaymentEligibleSaleStatus(sale.Status))
                    throw new ValidationException($"Sale {sale.Id} with status '{sale.Status ?? "unknown"}' cannot accept a payment.");
                var saleCustomerId = sale.CustomerId.GetValueOrDefault();
                if (saleCustomerId <= 0)
                    throw new ValidationException("A sale-linked customer payment requires a customer account.");
                if (payment.CustomerId.HasValue && payment.CustomerId.Value != saleCustomerId)
                    throw new ValidationException("The payment customer does not match the sale customer.");
                if (!string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)
                    || payment.SupplierId.HasValue)
                    throw new ValidationException("A sale-linked payment must be a customer payment.");

                var invoices = (await _invoiceRepo.GetBySaleIdAsync(sale.Id, cancellationToken).ConfigureAwait(false))
                    .Where(invoice => string.Equals(invoice.Status, "Active", StringComparison.OrdinalIgnoreCase) && invoice.AmountDue > 0m)
                    .OrderBy(invoice => invoice.InvoiceDate)
                    .ThenBy(invoice => invoice.Id)
                    .ToList();
                var outstandingRows = (await _outstandingRepo.GetBySaleIdAsync(saleCustomerId, sale.Id, cancellationToken).ConfigureAwait(false))
                    .Where(row => string.Equals(row.Status, "Open", StringComparison.OrdinalIgnoreCase) && row.Balance > 0m)
                    .OrderBy(row => row.TransactionDate)
                    .ThenBy(row => row.Id)
                    .ToList();

                var invoiceBalance = invoices.Sum(invoice => invoice.AmountDue);
                var receivableBalance = outstandingRows.Sum(row => row.Balance);
                if (invoiceBalance <= 0m || receivableBalance <= 0m || invoiceBalance != receivableBalance)
                    throw new ValidationException("The sale invoice and its customer receivable do not reconcile. Reconcile them before applying a payment.");
                if (payment.Amount > invoiceBalance)
                    throw new ValidationException("The payment exceeds the remaining balance for this sale.");

                if (existing != null
                    && !await _repo.TryTransitionStatusAsync(existing.Id, existing.Status ?? string.Empty, payment.Status, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException("The payment changed while it was being posted. Reload it and retry.");

                payment.CustomerId = saleCustomerId;
                payment.PaymentType = "Customer";
                payment.PurchaseId = null;
                if (payment.PaymentDate == default)
                    payment.PaymentDate = DateTime.UtcNow;
                EnsurePaymentNumber(payment);

                if (existing == null)
                {
                    payment = await _repo.AddAsync(payment, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _repo.UpdateAsync(payment, cancellationToken).ConfigureAwait(false);
                }

                await ApplyInvoicePaymentAsync(invoices, payment.Amount, cancellationToken).ConfigureAwait(false);
                await ApplyOutstandingPaymentAsync(outstandingRows, payment.Amount, cancellationToken).ConfigureAwait(false);

                await _auditService.LogRequiredAsync(
                    entityName: nameof(Payment),
                    entityId: payment.Id,
                    action: existing == null ? "Create" : "Update",
                    oldValues: existing,
                    newValues: payment,
                    userId: 1,
                    userName: "System",
                    description: $"Posted payment {payment.PaymentNo} of {payment.Amount:C2} to sale {sale.Id}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);

                if (ownsTransaction)
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return payment;
            }
            catch (Exception failure)
            {
                if (ownsTransaction || _unitOfWork.Transaction != null)
                {
                    try
                    {
                        await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception rollbackFailure)
                    {
                        // Keep the operation's original failure (especially cancellation)
                        // observable while retaining the cleanup failure for diagnostics.
                        failure.Data["RollbackFailure"] = rollbackFailure;
                    }
                }
                throw;
            }
        }

        private async Task ApplyInvoicePaymentAsync(IReadOnlyList<Invoice> invoices, decimal amount, CancellationToken cancellationToken)
        {
            var remaining = amount;
            foreach (var invoice in invoices)
            {
                if (remaining <= 0m) break;
                var applied = Math.Min(remaining, invoice.AmountDue);
                if (!await _invoiceRepo.TryApplyPaymentAsync(invoice.Id, applied, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException($"Invoice {invoice.Id} changed while the payment was being applied. No payment was committed.");

                await _auditService.LogRequiredAsync(
                    entityName: nameof(Invoice),
                    entityId: invoice.Id,
                    action: "PaymentApplied",
                    oldValues: new { invoice.AmountDue, invoice.Status },
                    newValues: new { AmountDue = invoice.AmountDue - applied, Status = invoice.AmountDue <= applied ? "Paid" : invoice.Status },
                    userId: 1,
                    userName: "System",
                    description: $"Applied {applied:C2} from payment to invoice {invoice.InvoiceNo}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                remaining -= applied;
            }

            if (remaining != 0m)
                throw new ValidationException("The invoice balances changed while the payment was being applied. No payment was committed.");
        }

        private async Task ApplyOutstandingPaymentAsync(IReadOnlyList<CustomerOutstanding> rows, decimal amount, CancellationToken cancellationToken)
        {
            var remaining = amount;
            foreach (var row in rows)
            {
                if (remaining <= 0m) break;
                var applied = Math.Min(remaining, row.Balance);
                if (!await _outstandingRepo.TryApplyPaymentAsync(row.Id, applied, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException($"Customer receivable {row.Id} changed while the payment was being applied. No payment was committed.");

                var updatedDescription = string.IsNullOrEmpty(row.Description)
                    ? $"Payment applied: {applied:C2}"
                    : row.Description + $" | Payment applied: {applied:C2}";
                await _auditService.LogRequiredAsync(
                    entityName: nameof(CustomerOutstanding),
                    entityId: row.Id,
                    action: "PaymentApplied",
                    oldValues: new { row.CreditAmount, row.Balance, row.Status, row.Description },
                    newValues: new
                    {
                        CreditAmount = row.CreditAmount + applied,
                        Balance = row.Balance - applied,
                        Status = row.Balance <= applied ? "Cleared" : row.Status,
                        Description = updatedDescription
                    },
                    userId: 1,
                    userName: "System",
                    description: $"Applied {applied:C2} from payment to sale {row.SaleId}",
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                remaining -= applied;
            }

            if (remaining != 0m)
                throw new ValidationException("The customer receivable balances changed while the payment was being applied. No payment was committed.");
        }

        private async Task<Payment> CreatePaymentAsync(Payment payment, CancellationToken cancellationToken)
        {
            var ownsTransaction = _unitOfWork.Transaction == null;
            if (ownsTransaction)
                await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                if (payment.SaleId.HasValue && IsPendingStatus(payment.Status))
                    await ValidatePendingSalePaymentAsync(null, payment, cancellationToken).ConfigureAwait(false);

                if (payment.PaymentDate == default)
                    payment.PaymentDate = DateTime.UtcNow;
                EnsurePaymentNumber(payment);

                var result = await _repo.AddAsync(payment, cancellationToken).ConfigureAwait(false);
                await _auditService.LogRequiredAsync(
                    nameof(Payment), result.Id, "Create", null, result, 1, "System",
                    $"Created payment {result.PaymentNo} - {result.Method}", cancellationToken).ConfigureAwait(false);

                if (ownsTransaction)
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return result;
            }
            catch (Exception failure)
            {
                if (ownsTransaction || _unitOfWork.Transaction != null)
                {
                    try
                    {
                        await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception rollbackFailure)
                    {
                        failure.Data["RollbackFailure"] = rollbackFailure;
                    }
                }

                throw;
            }
        }

        private async Task UpdatePaymentAsync(Payment existing, Payment payment, CancellationToken cancellationToken)
        {
            var ownsTransaction = _unitOfWork.Transaction == null;
            if (ownsTransaction)
                await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

            try
            {
                if (!IsPendingStatus(existing.Status)
                    || existing.UpdatedAt != payment.UpdatedAt)
                    throw new ValidationException("The payment changed since it was loaded or is no longer pending. Reload it and retry.");
                await ValidatePendingSalePaymentAsync(existing, payment, cancellationToken).ConfigureAwait(false);
                if (!await _repo.TryUpdatePendingAsync(payment, cancellationToken).ConfigureAwait(false))
                    throw new ValidationException("The payment changed since it was loaded or is no longer pending. Reload it and retry.");

                await _auditService.LogRequiredAsync(
                    nameof(Payment), payment.Id, "Update", existing, payment, 1, "System",
                    $"Updated payment {payment.PaymentNo}", cancellationToken).ConfigureAwait(false);

                if (ownsTransaction)
                    await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                if (ownsTransaction || _unitOfWork.Transaction != null)
                {
                    try
                    {
                        await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch (Exception rollbackFailure)
                    {
                        failure.Data["RollbackFailure"] = rollbackFailure;
                    }
                }

                throw;
            }
        }

        private async Task ValidatePendingSalePaymentAsync(Payment? existing, Payment payment, CancellationToken cancellationToken)
        {
            if (existing?.SaleId.HasValue == true
                && (!payment.SaleId.HasValue || payment.SaleId.Value != existing.SaleId.Value))
                throw new ValidationException("A pending payment cannot be detached from or moved to a different sale.");
            if (!payment.SaleId.HasValue)
                return;
            if (payment.SaleId.Value <= 0)
                throw new ValidationException("A valid sale is required for a sale-linked payment.");
            if (!string.Equals(payment.PaymentType, "Customer", StringComparison.OrdinalIgnoreCase)
                || payment.SupplierId.HasValue)
                throw new ValidationException("A sale-linked payment must be a customer payment.");
            var sale = await _saleRepo.GetByIdAsync(payment.SaleId.Value, cancellationToken).ConfigureAwait(false);
            if (sale == null)
                throw new ValidationException($"Sale {payment.SaleId.Value} was not found.");
            var saleCustomerId = sale.CustomerId.GetValueOrDefault();
            if (saleCustomerId <= 0)
                throw new ValidationException("A sale-linked customer payment requires a customer account.");
            if (payment.CustomerId.HasValue && payment.CustomerId.Value != saleCustomerId)
                throw new ValidationException("The payment customer does not match the sale customer.");
            payment.CustomerId = saleCustomerId;
            payment.PaymentType = "Customer";
            payment.PurchaseId = null;
        }

        private static void ValidatePayment(Payment payment)
        {
            if (payment.Amount <= 0m)
                throw new ValidationException("Payment amount must be greater than zero.");
            if (decimal.Round(payment.Amount, 2, MidpointRounding.AwayFromZero) != payment.Amount)
                throw new ValidationException("Payment amount must not have more than two decimal places.");
            if (string.IsNullOrWhiteSpace(payment.Method))
                throw new ValidationException("Payment method is required.");
            if (payment.SaleId.HasValue && payment.PurchaseId.HasValue)
                throw new ValidationException("A payment cannot be linked to both a sale and a purchase.");
            if (IsReversedStatus(payment.Status))
                throw new ValidationException("A payment reversal must be recorded as a separate ledger entry.");
        }

        private static void EnsurePaymentNumber(Payment payment)
        {
            if (string.IsNullOrWhiteSpace(payment.PaymentNo))
                payment.PaymentNo = $"PAY-{DateTime.UtcNow:yyyyMMdd}-{Random.Shared.Next(100000, 999999)}";
        }

        private static bool IsSettledStatus(string? status)
        {
            return string.Equals(status, "Cleared", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsImmutableStatus(string? status)
        {
            return IsSettledStatus(status) || IsReversedStatus(status);
        }

        private static bool IsReversedStatus(string? status)
        {
            return string.Equals(status, "Reversed", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPendingStatus(string? status)
        {
            return string.Equals(status, "Pending", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsPaymentEligibleSaleStatus(string? status)
        {
            return string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "PartiallyReturned", StringComparison.OrdinalIgnoreCase);
        }
    }
}
