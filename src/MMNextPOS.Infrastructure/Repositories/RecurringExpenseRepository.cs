using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public sealed class RecurringExpenseRepository : GenericRepository<RecurringExpenseTemplate>, IRecurringExpenseRepository
    {
        public RecurringExpenseRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "RecurringExpenseTemplates")
        {
        }

        public async Task<IReadOnlyList<RecurringExpenseTemplate>> GetDueForUpdateAsync(
            DateTime throughDate,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT *
FROM RecurringExpenseTemplates
WHERE IsDeleted = 0
  AND IsActive = 1
  AND (NextDueDate <= @ThroughDate OR (EndDate IS NOT NULL AND NextDueDate > EndDate))
ORDER BY NextDueDate, Id
FOR UPDATE";
            var rows = await Connection.QueryAsync<RecurringExpenseTemplate>(
                new CommandDefinition(sql, new { ThroughDate = throughDate.Date }, transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.AsList();
        }
    }
}
