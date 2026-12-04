using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IPurchaseDetailRepository : IRepository<PurchaseDetail>
    {
        Task<IReadOnlyList<PurchaseDetail>> GetByPurchaseIdAsync(
            int purchaseId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<PurchaseDetail>> GetByPurchaseIdForUpdateAsync(
            int purchaseId,
            CancellationToken cancellationToken = default);
    }
}
