using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IPurchaseRepository : IRepository<Purchase>
    {
        Task<Purchase?> GetByInvoiceNoAsync(string invoiceNo, CancellationToken cancellationToken = default);
        Task<Purchase?> GetByIdForUpdateAsync(int purchaseId, CancellationToken cancellationToken = default);
    }
}
