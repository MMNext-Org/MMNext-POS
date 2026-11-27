using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for managing remote warehouse (Starman partner site) registrations.
    /// </summary>
    public interface IRemoteWarehouseService
    {
        Task<RemoteWarehouse?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<RemoteWarehouse?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<RemoteWarehouse>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<RemoteWarehouse>> GetActiveAsync(CancellationToken cancellationToken = default);
        Task<RemoteWarehouse> AddAsync(RemoteWarehouse warehouse, CancellationToken cancellationToken = default);
        Task UpdateAsync(RemoteWarehouse warehouse, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);
    }
}
