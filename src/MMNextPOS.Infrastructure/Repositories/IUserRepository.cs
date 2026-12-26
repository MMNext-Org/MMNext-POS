using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IUserRepository : IRepository<User>
    {
        /// <summary>
        /// Login lookup across tenants: authentication happens before a
        /// tenant context exists, and Username is globally unique, so this
        /// deliberately has no TenantId filter (QA 2026-12, finding C2).
        /// The caller must set the tenant context from the returned user
        /// before any further data access.
        /// </summary>
        Task<User?> GetByUsernameAcrossTenantsAsync(string username, CancellationToken cancellationToken = default);
    }
}
