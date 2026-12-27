using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ICompanyRepository : IRepository<Company>
    {
        /// <summary>
        /// All tenants (companies), bypassing the tenant filter.
        /// Super-admin/billing use only: normal company reads stay
        /// tenant-filtered so a tenant only ever sees itself.
        /// </summary>
        Task<IReadOnlyList<Company>> GetAllTenantsAsync(CancellationToken cancellationToken = default);
    }
}
