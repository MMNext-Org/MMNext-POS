using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IPurchaseReturnDetailRepository : IRepository<PurchaseReturnDetail>
    {
        Task<IReadOnlyList<PurchaseReturnDetail>> GetByPurchaseReturnIdForUpdateAsync(
            int returnId,
            CancellationToken cancellationToken = default);
    }
}
