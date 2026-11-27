using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for reading sale price change history. Price changes are written by the
    /// product workflow; this service exposes them for the history page.
    /// </summary>
    public class SalePriceHistoryService : ISalePriceHistoryService
    {
        private readonly ISalePriceHistoryRepository _repo;

        public SalePriceHistoryService(ISalePriceHistoryRepository repo)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        }

        public Task<SalePriceHistory> AddAsync(SalePriceHistory history, CancellationToken cancellationToken = default)
            => _repo.AddAsync(history, cancellationToken);

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
            => _repo.DeleteAsync(id, cancellationToken);

        public Task<IReadOnlyList<SalePriceHistory>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public async Task<IReadOnlyList<SalePriceHistory>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default)
        {
            var all = await _repo.GetAllAsync(cancellationToken);
            return all
                .Where(h => h.ProductId == productId && !h.IsDeleted)
                .OrderByDescending(h => h.EffectiveDate)
                .ToList();
        }

        public Task<SalePriceHistory?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public Task UpdateAsync(SalePriceHistory history, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(history, cancellationToken);
    }
}
