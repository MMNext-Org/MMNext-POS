using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class PurchaseDetailService : IPurchaseDetailService
    {
        private readonly IPurchaseDetailRepository _repo;
        private readonly IPurchaseService _purchaseService;

        public PurchaseDetailService(IPurchaseDetailRepository repo, IPurchaseService purchaseService)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _purchaseService = purchaseService ?? throw new ArgumentNullException(nameof(purchaseService));
        }

        public Task<PurchaseDetail?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _repo.GetByIdAsync(id, cancellationToken);
        }

        public async Task<IReadOnlyList<PurchaseDetail>> GetByPurchaseIdAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            return await _repo.GetByPurchaseIdAsync(purchaseId, cancellationToken).ConfigureAwait(false);
        }

        public Task<PurchaseDetail> AddAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            return _purchaseService.AddPurchaseDetailAsync(detail, cancellationToken);
        }

        public Task UpdateAsync(PurchaseDetail detail, CancellationToken cancellationToken = default)
        {
            if (detail == null) throw new ArgumentNullException(nameof(detail));
            return _purchaseService.UpdatePurchaseDetailAsync(detail, cancellationToken);
        }

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            return _purchaseService.DeletePurchaseDetailAsync(id, cancellationToken);
        }
    }
}
