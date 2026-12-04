using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IStarCashFlowReportRepository : IRepository<StarCashFlowReport>
    {
        Task<IReadOnlyList<StarCashFlowReport>> GetByLocationAndDateRangeAsync(
            int locationId,
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default);
    }
}
