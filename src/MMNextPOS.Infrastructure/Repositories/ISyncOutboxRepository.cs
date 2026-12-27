using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISyncOutboxRepository : IRepository<SyncOutboxEvent>
    {
        /// <summary>Oldest due Pending/Failed events for the current tenant.</summary>
        Task<IReadOnlyList<SyncOutboxEvent>> GetDueAsync(DateTime nowUtc, int batchSize, CancellationToken cancellationToken = default);

        Task<SyncOutboxEvent?> GetByEventIdAsync(string eventId, CancellationToken cancellationToken = default);
    }
}
