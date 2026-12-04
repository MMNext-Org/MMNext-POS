using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// Test-only audit decorator that delegates best-effort logging but throws for
    /// required audit writes, allowing sale transaction rollback to be tested.
    /// </summary>
    public sealed class ThrowingAuditService : IAuditService
    {
        private readonly IAuditService _inner;
        private readonly System.Exception _exception;

        public ThrowingAuditService(IAuditService inner, System.Exception exception)
        {
            _inner = inner;
            _exception = exception;
        }

        public Task LogAsync(
            string entityName,
            int entityId,
            string action,
            object? oldValues,
            object? newValues,
            int? userId = null,
            string? userName = null,
            string? description = null,
            CancellationToken cancellationToken = default)
        {
            return _inner.LogAsync(entityName, entityId, action, oldValues, newValues, userId, userName, description, cancellationToken);
        }

        public Task LogRequiredAsync(
            string entityName,
            int entityId,
            string action,
            object? oldValues,
            object? newValues,
            int? userId = null,
            string? userName = null,
            string? description = null,
            CancellationToken cancellationToken = default)
        {
            throw _exception;
        }
    }
}
