using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class SalesReturnDetailService : ISalesReturnDetailService
    {
        private readonly ISalesReturnDetailRepository _repo;

        public SalesReturnDetailService(ISalesReturnDetailRepository repo, IAuditService auditService)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _ = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        public Task<IReadOnlyList<SalesReturnDetail>> GetAllAsync(CancellationToken cancellationToken = default) =>
            _repo.GetAllAsync(cancellationToken);

        public Task<SalesReturnDetail?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            _repo.GetByIdAsync(id, cancellationToken);

        public Task<SalesReturnDetail> AddAsync(SalesReturnDetail salesReturnDetail, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Return details must be created through ISalesService.ProcessReturnAsync.");

        public Task UpdateAsync(SalesReturnDetail salesReturnDetail, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Processed return details are immutable.");

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Processed return details cannot be deleted because stock and payment ledgers depend on them.");
    }
}
