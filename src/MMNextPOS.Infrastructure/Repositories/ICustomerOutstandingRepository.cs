using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ICustomerOutstandingRepository : IRepository<CustomerOutstanding>
    {
        Task<IReadOnlyList<CustomerOutstanding>> GetByCustomerIdAsync(int customerId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<CustomerOutstanding>> GetBySaleIdAsync(int customerId, int saleId, CancellationToken cancellationToken = default);
        Task<bool> TryApplyPaymentAsync(int outstandingId, decimal amount, CancellationToken cancellationToken = default);
    }
}
