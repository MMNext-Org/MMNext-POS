using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IReportMenusRepository : IRepository<ReportMenus>
    {
        Task<bool> UpdateIfNotDeletedAsync(ReportMenus reportMenu, CancellationToken cancellationToken = default);
        Task<bool> DeleteIfNotDeletedAsync(int id, CancellationToken cancellationToken = default);
    }
}
