using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class ChangeDateLogRepository : GenericRepository<ChangeDateLog>, IChangeDateLogRepository
    {
        public ChangeDateLogRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "ChangeDateLogs")
        {
        }

        public Task<ChangeDateLog?> GetLatestByEntityAsync(
            string entityName,
            int entityId,
            string action,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT *
FROM ChangeDateLogs
WHERE EntityName = @EntityName
  AND EntityId = @EntityId
  AND Action = @Action
  AND IsDeleted = 0
ORDER BY CreatedAt DESC, Id DESC
LIMIT 1";
            return Connection.QuerySingleOrDefaultAsync<ChangeDateLog>(new CommandDefinition(
                sql,
                new { EntityName = entityName, EntityId = entityId, Action = action },
                transaction: Transaction,
                cancellationToken: cancellationToken));
        }
    }
}
