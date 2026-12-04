using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public interface IRecurringExpenseService
    {
        Task<RecurringExpenseTemplate?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<RecurringExpenseTemplate>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<RecurringExpenseTemplate> AddAsync(RecurringExpenseTemplate template, CancellationToken cancellationToken = default);
        Task UpdateAsync(RecurringExpenseTemplate template, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);
        Task<RecurringExpenseGenerationResult> GenerateDueExpensesAsync(DateTime throughDate, CancellationToken cancellationToken = default);
    }
}
