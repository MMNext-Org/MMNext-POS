using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISerialTrackingRepository : IRepository<SerialTracking>
    {
        Task<IReadOnlyList<SerialTracking>> GetBySerialNumberIdAsync(int serialNumberId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SerialTracking>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SerialTracking>> GetByLocationAsync(int locationId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SerialTracking>> GetByMovementTypeAsync(SerialMovementType movementType, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SerialTracking>> GetByDateRangeAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);
        Task<int> CountCurrentSaleAssignmentsAsync(int saleId, int saleDetailId, CancellationToken cancellationToken = default);
    }

    public class SerialTrackingRepository : GenericRepository<SerialTracking>, ISerialTrackingRepository
    {
        public SerialTrackingRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "SerialTrackings")
        {
        }

        public async Task<int> CountCurrentSaleAssignmentsAsync(int saleId, int saleDetailId, CancellationToken cancellationToken = default)
        {
            // MovementType may be persisted as its enum label or numeric text; later return/resale rows supersede a sale.
            const string sql = @"SELECT COUNT(DISTINCT assignment.SerialNumberId)
FROM SerialTrackings assignment
WHERE assignment.SaleDetailId = @SaleDetailId
  AND assignment.ReferenceId = @SaleId
  AND assignment.ReferenceType = 'Sale'
  AND assignment.MovementType IN ('Sold', '1')
  AND assignment.IsDeleted = 0
  AND NOT EXISTS (
      SELECT 1
      FROM SerialTrackings laterMovement
      WHERE laterMovement.SerialNumberId = assignment.SerialNumberId
        AND laterMovement.Id > assignment.Id
        AND laterMovement.IsDeleted = 0
        AND laterMovement.MovementType IN ('Sold', '1', 'Returned', '2')
  )";
            return await Connection.ExecuteScalarAsync<int>(new CommandDefinition(
                sql,
                new { SaleId = saleId, SaleDetailId = saleDetailId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SerialTracking>> GetBySerialNumberIdAsync(int serialNumberId, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(st => st.SerialNumberId == serialNumberId).OrderByDescending(st => st.Timestamp).ToList();
        }

        public async Task<IReadOnlyList<SerialTracking>> GetByProductIdAsync(int productId, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(st => st.SerialNumber != null && st.SerialNumber.ProductId == productId).ToList();
        }

        public async Task<IReadOnlyList<SerialTracking>> GetByLocationAsync(int locationId, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(st => st.FromLocationId == locationId || st.ToLocationId == locationId).ToList();
        }

        public async Task<IReadOnlyList<SerialTracking>> GetByMovementTypeAsync(SerialMovementType movementType, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(st => st.MovementType == movementType).ToList();
        }

        public async Task<IReadOnlyList<SerialTracking>> GetByDateRangeAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(st => st.Timestamp >= from && st.Timestamp <= to).OrderByDescending(st => st.Timestamp).ToList();
        }
    }
}
