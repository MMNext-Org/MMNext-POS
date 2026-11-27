using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for managing remote warehouse registrations (Starman partner sites).
    /// </summary>
    public class RemoteWarehouseService : IRemoteWarehouseService
    {
        private readonly IRemoteWarehouseRepository _repo;

        public RemoteWarehouseService(IRemoteWarehouseRepository repo)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        }

        public Task<RemoteWarehouse> AddAsync(RemoteWarehouse warehouse, CancellationToken cancellationToken = default)
            => _repo.AddAsync(warehouse, cancellationToken);

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
            => _repo.DeleteAsync(id, cancellationToken);

        public async Task<IReadOnlyList<RemoteWarehouse>> GetActiveAsync(CancellationToken cancellationToken = default)
        {
            var all = await _repo.GetAllAsync(cancellationToken);
            return all.Where(w => w.IsActive && !w.IsDeleted).OrderBy(w => w.Name).ToList();
        }

        public Task<IReadOnlyList<RemoteWarehouse>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public async Task<RemoteWarehouse?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;

            var all = await _repo.GetAllAsync(cancellationToken);
            return all.FirstOrDefault(w => string.Equals(w.Code, code, StringComparison.OrdinalIgnoreCase));
        }

        public Task<RemoteWarehouse?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public Task UpdateAsync(RemoteWarehouse warehouse, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(warehouse, cancellationToken);
    }
}
