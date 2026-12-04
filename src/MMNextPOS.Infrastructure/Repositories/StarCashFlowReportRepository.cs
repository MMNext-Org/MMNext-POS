using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class StarCashFlowReportRepository : GenericRepository<StarCashFlowReport>, IStarCashFlowReportRepository
    {
        public StarCashFlowReportRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "StarCashFlowReports")
        {
        }

        public async Task<IReadOnlyList<StarCashFlowReport>> GetByLocationAndDateRangeAsync(
            int locationId,
            DateTime fromDate,
            DateTime toDate,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT *
FROM StarCashFlowReports
WHERE LocationId = @LocationId
  AND ReportDate >= @FromDate
  AND ReportDate <= @ToDate
  AND IsDeleted = 0
ORDER BY ReportDate";

            var reports = await Connection.QueryAsync<StarCashFlowReport>(
                new CommandDefinition(
                    sql,
                    new { LocationId = locationId, FromDate = fromDate, ToDate = toDate },
                    transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);

            return reports.AsList();
        }
    }
}
