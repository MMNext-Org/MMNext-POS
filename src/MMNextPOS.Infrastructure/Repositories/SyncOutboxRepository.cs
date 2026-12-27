using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SyncOutboxRepository : GenericRepository<SyncOutboxEvent>, ISyncOutboxRepository
    {
        public SyncOutboxRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "SyncOutboxEvents")
        {
        }

        public async Task<IReadOnlyList<SyncOutboxEvent>> GetDueAsync(
            DateTime nowUtc, int batchSize, CancellationToken cancellationToken = default)
        {
            const string sql = @"
                SELECT * FROM `SyncOutboxEvents`
                WHERE `TenantId` = @TenantId AND `IsDeleted` = 0
                  AND `Status` IN ('Pending', 'Failed')
                  AND (`NextAttemptAt` IS NULL OR `NextAttemptAt` <= @NowUtc)
                ORDER BY `Id` ASC
                LIMIT @BatchSize";
            var rows = await Connection.QueryAsync<SyncOutboxEvent>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, NowUtc = nowUtc, BatchSize = Math.Max(1, batchSize) },
                    transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.ToList();
        }

        public async Task<SyncOutboxEvent?> GetByEventIdAsync(string eventId, CancellationToken cancellationToken = default)
        {
            const string sql = @"
                SELECT * FROM `SyncOutboxEvents`
                WHERE `TenantId` = @TenantId AND `EventId` = @EventId AND `IsDeleted` = 0
                LIMIT 1";
            return await Connection.QueryFirstOrDefaultAsync<SyncOutboxEvent>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, EventId = eventId },
                    transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
