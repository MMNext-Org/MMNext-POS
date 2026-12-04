using System.Collections.Generic;
using System;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IPaymentRepository : IRepository<Payment>
    {
        Task<IReadOnlyList<Payment>> GetBySaleAsync(int saleId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Payment>> GetByPurchaseAsync(int purchaseId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Payment>> GetByCustomerAsync(int customerId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Payment>> GetBySupplierAsync(int supplierId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Payment>> GetByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
        Task<Payment?> GetByIdForUpdateAsync(int paymentId, CancellationToken cancellationToken = default);
        Task<bool> TryTransitionStatusAsync(int paymentId, string expectedStatus, string newStatus, CancellationToken cancellationToken = default);
        Task<bool> TryUpdatePendingAsync(Payment payment, CancellationToken cancellationToken = default);
        Task<bool> TryDeletePendingAsync(int paymentId, CancellationToken cancellationToken = default);
    }
}
