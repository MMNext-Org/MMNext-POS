using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ITenantActivationCodeRepository : IRepository<TenantActivationCode>
    {
        /// <summary>
        /// Looks up a code by hash across tenants. Activation happens before
        /// the tenant is known, so this lookup is deliberately not
        /// tenant-filtered; the hash itself is the secret.
        /// </summary>
        Task<TenantActivationCode?> GetByCodeHashAsync(string codeHash, CancellationToken cancellationToken = default);
    }
}
