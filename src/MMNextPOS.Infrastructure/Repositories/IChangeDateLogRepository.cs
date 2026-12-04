using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IChangeDateLogRepository : IRepository<ChangeDateLog>
    {
        Task<ChangeDateLog?> GetLatestByEntityAsync(string entityName, int entityId, string action, CancellationToken cancellationToken = default);
    }
}
