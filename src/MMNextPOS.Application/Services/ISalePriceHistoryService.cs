using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for reading sale price change history.
    /// </summary>
    public interface ISalePriceHistoryService
    {
        Task<SalePriceHistory?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalePriceHistory>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalePriceHistory>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default);
        Task<SalePriceHistory> AddAsync(SalePriceHistory history, CancellationToken cancellationToken = default);
        Task UpdateAsync(SalePriceHistory history, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);
    }
}
