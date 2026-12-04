using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IStockMovementDetailRepository : IRepository<StockMovementDetail>
    {
        Task<StockMovementDetail?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default);
    }
}
