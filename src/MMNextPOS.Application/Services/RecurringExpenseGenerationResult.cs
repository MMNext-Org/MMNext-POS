using System.Collections.Generic;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    public sealed record RecurringExpenseGenerationResult(
        IReadOnlyList<Expense> GeneratedExpenses,
        bool HasMoreDue);
}
