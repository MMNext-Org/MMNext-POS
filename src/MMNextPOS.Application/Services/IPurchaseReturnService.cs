using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public interface IPurchaseReturnService
    {
        Task<PurchaseReturn?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PurchaseReturn>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<PagedResult<PurchaseReturn>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<PurchaseReturnDetail>> GetPurchaseReturnDetailsAsync(
            int purchaseReturnId,
            CancellationToken cancellationToken = default);

        Task<PurchaseReturn> CreatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default);

        Task<PurchaseReturn> UpdatePurchaseReturnAsync(
            PurchaseReturn returnOrder,
            IEnumerable<PurchaseReturnDetail> details,
            CancellationToken cancellationToken = default);

        Task<PurchaseReturn> ReceivePurchaseReturnAsync(
            int returnId,
            IEnumerable<(int detailId, int receivedQuantity)> receivedItems,
            CancellationToken cancellationToken = default);

        Task<PurchaseReturn> CancelPurchaseReturnAsync(
            int returnId,
            CancellationToken cancellationToken = default);

        Task<int> GetAvailableStockAsync(int productId, CancellationToken cancellationToken = default);
        Task<bool> HasSufficientStockAsync(int productId, int quantity, CancellationToken cancellationToken = default);
    }
}
