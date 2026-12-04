using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISaleRepository
    {
        Task<Sale> CreateAsync(Sale sale, CancellationToken cancellationToken = default);
        Task<Sale> CreateSaleWithDetailsAsync(Sale sale, IEnumerable<SaleDetail> details, CancellationToken cancellationToken = default);
        Task<Sale?> GetByRequestKeyAsync(string requestKey, CancellationToken cancellationToken = default);
        Task SaveReceiptTextAsync(int saleId, string receiptText, CancellationToken cancellationToken = default);
        Task AddDetailAsync(SaleDetail detail, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Sale>> GetRecentAsync(int count = 20, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Sale>> GetRecentAsync(int count, int? locationId, CancellationToken cancellationToken);
        Task<IReadOnlyList<TopProductSummary>> GetTopSellingProductsAsync(System.DateTime fromDateInclusiveUtc, System.DateTime toDateExclusiveUtc, int? locationId, int maxRecords, CancellationToken cancellationToken = default);
        Task<Sale?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<Sale?> GetByInvoiceNoAsync(string invoiceNo, CancellationToken cancellationToken = default);
        Task<Sale?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Sale>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<Sale>> GetBySaleDateRangeAsync(System.DateTime fromDateInclusiveUtc, System.DateTime toDateExclusiveUtc, CancellationToken cancellationToken = default);
        Task<decimal> GetTodayTotalAsync(CancellationToken cancellationToken = default);
        Task<decimal> GetTodayTotalAsync(int? locationId, CancellationToken cancellationToken = default);
        Task UpdateAsync(Sale sale, CancellationToken cancellationToken = default);
        Task<bool> TryTransitionStatusAsync(int saleId, string? expectedStatus, string newStatus, CancellationToken cancellationToken = default);
    }
}
