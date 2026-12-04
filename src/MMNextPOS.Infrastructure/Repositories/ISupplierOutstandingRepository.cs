using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISupplierOutstandingRepository : IRepository<SupplierOutstanding>
    {
        Task<IReadOnlyList<SupplierOutstanding>> GetBySupplierIdAsync(int supplierId, CancellationToken cancellationToken = default);
    }
}
