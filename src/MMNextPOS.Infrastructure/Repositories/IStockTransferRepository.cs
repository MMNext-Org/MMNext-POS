using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IStockTransferRepository : IRepository<StockTransfer>
    {
        Task<StockTransfer?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default);
    }
}
