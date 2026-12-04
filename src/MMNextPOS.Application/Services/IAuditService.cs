using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public interface IAuditService
    {
        /// <summary>Best-effort audit logging that suppresses persistence errors.</summary>
        Task LogAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
            int? userId = null, string? userName = null, string? description = null, CancellationToken cancellationToken = default);

        /// <summary>Writes a required audit record and propagates failures to the transactional caller.</summary>
        Task LogRequiredAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
            int? userId = null, string? userName = null, string? description = null, CancellationToken cancellationToken = default);
    }
}
