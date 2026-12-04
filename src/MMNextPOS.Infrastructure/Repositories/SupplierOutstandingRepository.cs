using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SupplierOutstandingRepository : GenericRepository<SupplierOutstanding>, ISupplierOutstandingRepository
    {
        public SupplierOutstandingRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "SupplierOutstandings")
        {
        }

        public async Task<IReadOnlyList<SupplierOutstanding>> GetBySupplierIdAsync(int supplierId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM SupplierOutstandings
WHERE SupplierId = @SupplierId
  AND IsDeleted = 0
ORDER BY TransactionDate, Id";
            var rows = await Connection.QueryAsync<SupplierOutstanding>(new CommandDefinition(
                sql,
                new { SupplierId = supplierId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }
    }
}
