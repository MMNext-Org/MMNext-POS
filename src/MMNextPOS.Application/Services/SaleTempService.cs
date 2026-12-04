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
    public class SaleTempService : ISaleTempService
    {
        private readonly ISaleTempRepository _repo;
        private readonly ISaleTempDetailRepository _detailRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;
        private readonly IUserSession _userSession;

        public SaleTempService(
            ISaleTempRepository repo,
            ISaleTempDetailRepository detailRepo,
            IUnitOfWork unitOfWork,
            IAuditService auditService,
            IUserSession userSession)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _detailRepo = detailRepo ?? throw new ArgumentNullException(nameof(detailRepo));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
        }

        public Task<SaleTemp> AddAsync(SaleTemp saleTemp, CancellationToken cancellationToken = default)
            => _repo.AddAsync(saleTemp, cancellationToken);

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            ValidateDraftId(id);
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await DeleteDraftCoreAsync(id, cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task DeleteWithinTransactionAsync(int id, CancellationToken cancellationToken = default)
        {
            ValidateDraftId(id);
            if (_unitOfWork.Transaction is null)
                throw new InvalidOperationException("An active Unit-of-Work transaction is required to delete a held draft within another operation.");

            await DeleteDraftCoreAsync(id, cancellationToken).ConfigureAwait(false);
        }

        private async Task DeleteDraftCoreAsync(int id, CancellationToken cancellationToken)
        {
            var existing = await _repo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            if (existing is null)
                return;

            await _detailRepo.DeleteBySaleTempIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            var actor = GetAuditActor();
            await _auditService.LogRequiredAsync(nameof(SaleTemp), id, "Delete", existing, null,
                actor.UserId, actor.UserName, $"Deleted held sale draft {id}", cancellationToken).ConfigureAwait(false);
        }

        private static void ValidateDraftId(int id)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException(nameof(id));
        }

        public Task<IReadOnlyList<SaleTemp>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public Task<SaleTemp?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public async Task<SaleTemp> SaveDraftWithDetailsAsync(
            SaleTemp saleTemp,
            IReadOnlyCollection<SaleTempDetail> details,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(saleTemp);
            ArgumentNullException.ThrowIfNull(details);
            if (saleTemp.Id < 0)
                throw new ArgumentOutOfRangeException(nameof(saleTemp), "A draft ID cannot be negative.");

            var normalizedDetails = NormalizeDetails(details);
            if (normalizedDetails.Count == 0)
                throw new ValidationException("A held sale must contain at least one product line.");
            if (!saleTemp.CustomerId.HasValue || saleTemp.CustomerId.Value <= 0)
                throw new ValidationException("A customer is required to hold a sale.");

            var actor = GetAuditActor();
            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                SaleTemp? existing = null;
                var isNew = saleTemp.Id == 0;
                if (!isNew)
                {
                    existing = await _repo.GetByIdAsync(saleTemp.Id, cancellationToken).ConfigureAwait(false)
                        ?? throw new ValidationException($"Held sale draft {saleTemp.Id} was not found.");
                    if (!IsEditableDraftStatus(existing.Status))
                        throw new ValidationException("Only an active held sale can be updated.");

                    saleTemp.CreatedByUserId = existing.CreatedByUserId;
                }
                else
                {
                    saleTemp.CreatedByUserId = actor.UserId;
                }

                saleTemp.Status = "Draft";
                saleTemp.DiscountAmount = normalizedDetails.Sum(detail => detail.DiscountAmount);
                saleTemp.TaxAmount = normalizedDetails.Sum(detail => detail.TaxAmount);
                saleTemp.TotalAmount = normalizedDetails.Sum(detail =>
                    Math.Round(detail.Quantity * detail.UnitPrice, 2, MidpointRounding.ToEven));
                saleTemp.NetAmount = normalizedDetails.Sum(detail => detail.LineTotal);

                if (isNew)
                {
                    saleTemp = await _repo.AddAsync(saleTemp, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await _repo.UpdateAsync(saleTemp, cancellationToken).ConfigureAwait(false);
                    await _detailRepo.DeleteBySaleTempIdAsync(saleTemp.Id, cancellationToken).ConfigureAwait(false);
                }

                foreach (var detail in normalizedDetails)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    detail.SaleTempId = saleTemp.Id;
                    await _detailRepo.AddAsync(detail, cancellationToken).ConfigureAwait(false);
                }

                var newValues = new { Draft = saleTemp, Details = normalizedDetails };
                await _auditService.LogRequiredAsync(nameof(SaleTemp), saleTemp.Id, isNew ? "Create" : "Update",
                    existing, newValues, actor.UserId, actor.UserName,
                    $"{(isNew ? "Saved" : "Updated")} held sale draft {saleTemp.Id} with {normalizedDetails.Count} lines",
                    cancellationToken).ConfigureAwait(false);
                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return saleTemp;
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public Task UpdateAsync(SaleTemp saleTemp, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(saleTemp, cancellationToken);

        public Task<IReadOnlyList<SaleTemp>> GetDraftsByStatusAsync(string status, CancellationToken cancellationToken = default)
            => _repo.GetDraftsByStatusAsync(status, cancellationToken);

        private static List<SaleTempDetail> NormalizeDetails(IEnumerable<SaleTempDetail> details)
        {
            var normalized = new List<SaleTempDetail>();
            foreach (var detail in details)
            {
                ArgumentNullException.ThrowIfNull(detail);
                if (detail.ProductId <= 0)
                    throw new ValidationException("Every held-sale line must reference a valid product.");
                if (detail.Quantity <= 0)
                    throw new ValidationException("Held-sale quantities must be greater than zero.");
                if (detail.UnitPrice < 0m || detail.DiscountAmount < 0m || detail.TaxAmount < 0m)
                    throw new ValidationException("Held-sale prices, discounts, and taxes cannot be negative.");

                var unitPrice = Math.Round(detail.UnitPrice, 2, MidpointRounding.ToEven);
                var lineSubtotal = Math.Round(detail.Quantity * unitPrice, 2, MidpointRounding.ToEven);
                var discount = Math.Round(detail.DiscountAmount, 2, MidpointRounding.ToEven);
                var tax = Math.Round(detail.TaxAmount, 2, MidpointRounding.ToEven);
                if (discount > lineSubtotal)
                    throw new ValidationException("A held-sale line discount cannot exceed its subtotal.");

                normalized.Add(new SaleTempDetail
                {
                    ProductId = detail.ProductId,
                    Quantity = detail.Quantity,
                    UnitPrice = unitPrice,
                    DiscountAmount = discount,
                    TaxAmount = tax,
                    LineTotal = Math.Round(lineSubtotal - discount + tax, 2, MidpointRounding.ToEven),
                    Notes = detail.Notes
                });
            }

            return normalized;
        }

        private static bool IsEditableDraftStatus(string? status)
            => string.Equals(status, "Draft", StringComparison.OrdinalIgnoreCase)
                || string.Equals(status, "Active", StringComparison.OrdinalIgnoreCase);

        private (int? UserId, string UserName) GetAuditActor()
        {
            var user = _userSession.CurrentUser;
            int? userId = user is { Id: > 0 } ? user.Id : null;
            var userName = user?.FullName;
            if (string.IsNullOrWhiteSpace(userName))
                userName = user?.Username;
            if (string.IsNullOrWhiteSpace(userName))
                userName = "System";
            return (userId, userName);
        }

        private async Task TryRollbackAsync(Exception originalFailure)
        {
            try
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                originalFailure.Data["RollbackFailure"] = rollbackFailure;
            }
        }
    }
}
