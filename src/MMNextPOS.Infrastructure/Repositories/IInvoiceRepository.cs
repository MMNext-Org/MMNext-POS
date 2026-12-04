using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IInvoiceRepository : IRepository<Invoice>
    {
        /// <summary>
        /// Gets all invoices for a specific sale.
        /// </summary>
        Task<IReadOnlyList<Invoice>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Applies a payment only when the active invoice still has sufficient balance.
        /// </summary>
        Task<bool> TryApplyPaymentAsync(int invoiceId, decimal amount, CancellationToken cancellationToken = default);
    }
}
