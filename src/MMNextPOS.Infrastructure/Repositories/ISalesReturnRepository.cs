using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISalesReturnRepository : IRepository<SalesReturn>
    {
        /// <summary>Gets completed return headers linked to posted sales in the supplied UTC SaleDate range.</summary>
        Task<IReadOnlyList<SalesReturn>> GetCompletedBySaleDateRangeAsync(DateTime fromSaleDateInclusiveUtc, DateTime toSaleDateExclusiveUtc, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalesReturn>> GetByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalesReturn>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default);
        Task<SalesReturn?> GetByRequestKeyAsync(string requestKey, CancellationToken cancellationToken = default);
    }
}
