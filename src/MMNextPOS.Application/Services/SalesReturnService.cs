using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class SalesReturnService : ISalesReturnService
    {
        private readonly ISalesReturnRepository _repo;

        public SalesReturnService(ISalesReturnRepository repo, IAuditService auditService)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _ = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        public Task<SalesReturn?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
            _repo.GetByIdAsync(id, cancellationToken);

        public Task<IReadOnlyList<SalesReturn>> GetAllAsync(CancellationToken cancellationToken = default) =>
            _repo.GetAllAsync(cancellationToken);

        public Task<PagedResult<SalesReturn>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
            _repo.GetPageAsync(page, pageSize, cancellationToken);

        public Task<SalesReturn> AddAsync(SalesReturn salesReturn, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Sales returns must be created through ISalesService.ProcessReturnAsync so stock and ledgers reconcile atomically.");

        public Task UpdateAsync(SalesReturn salesReturn, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Processed sales returns are immutable; use a dedicated, audited reversal workflow if corrections are needed.");

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Processed sales returns cannot be deleted because they are linked to stock and payment ledgers.");
    }
}
