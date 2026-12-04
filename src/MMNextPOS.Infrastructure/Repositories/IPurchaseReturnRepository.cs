using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IPurchaseReturnRepository : IRepository<PurchaseReturn>
    {
        Task<PurchaseReturn?> GetByIdForUpdateAsync(int returnId, CancellationToken cancellationToken = default);
    }
}
