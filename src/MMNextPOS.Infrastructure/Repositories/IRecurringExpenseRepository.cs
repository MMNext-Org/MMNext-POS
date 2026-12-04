using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IRecurringExpenseRepository : IRepository<RecurringExpenseTemplate>
    {
        Task<IReadOnlyList<RecurringExpenseTemplate>> GetDueForUpdateAsync(DateTime throughDate, CancellationToken cancellationToken = default);
    }
}
