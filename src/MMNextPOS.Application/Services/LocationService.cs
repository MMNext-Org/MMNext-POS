using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class LocationService : ILocationService
    {
        private readonly ILocationRepository _repo;
        private readonly IProductLocationStockRepository? _locationStockRepo;

        public LocationService(
            ILocationRepository repo,
            IProductLocationStockRepository? locationStockRepo = null)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _locationStockRepo = locationStockRepo;
        }

        public Task<Location> AddAsync(Location location, CancellationToken cancellationToken = default)
            => _repo.AddAsync(location, cancellationToken);

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            // Never orphan stock: a location still holding tracked
            // balances must be emptied (transfer/issue) first.
            if (_locationStockRepo != null)
            {
                var balances = await _locationStockRepo.GetByLocationAsync(id, cancellationToken)
                    .ConfigureAwait(false);
                var held = balances.Where(b => b.Quantity > 0).Sum(b => b.Quantity);
                if (held > 0)
                    throw new InvalidOperationException(
                        $"Location still holds {held} unit(s) of tracked stock. Transfer or issue it before deleting.");
            }
            await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public Task<IReadOnlyList<Location>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public Task<Location?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public Task UpdateAsync(Location location, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(location, cancellationToken);
    }
}
