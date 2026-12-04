using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IStockMovementRepository : IRepository<StockMovement>
    {
        Task<StockMovement?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default);
    }
}
