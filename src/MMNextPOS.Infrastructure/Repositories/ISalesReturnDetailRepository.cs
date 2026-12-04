using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ISalesReturnDetailRepository : IRepository<SalesReturnDetail>
    {
        /// <summary>
        /// Gets all return details for a specific sale detail.
        /// </summary>
        Task<IReadOnlyList<SalesReturnDetail>> GetBySaleDetailIdAsync(int saleDetailId, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<SalesReturnDetail>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default);

        /// <summary>
        /// Gets completed return lines whose header ReturnDate is within the inclusive range,
        /// resolving the product from the original sale detail.
        /// </summary>
        Task<IReadOnlyList<SalesReturnDetail>> GetByReturnDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default);
    }
}
