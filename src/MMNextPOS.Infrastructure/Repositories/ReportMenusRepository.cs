using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class ReportMenusRepository : GenericRepository<ReportMenus>, IReportMenusRepository
    {
        public ReportMenusRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "ReportMenus")
        {
        }

        public Task<bool> UpdateIfNotDeletedAsync(ReportMenus reportMenu, CancellationToken cancellationToken = default)
        {
            return UpdateIfNotDeletedEntityAsync(reportMenu, cancellationToken);
        }

        public Task<bool> DeleteIfNotDeletedAsync(int id, CancellationToken cancellationToken = default)
        {
            return DeleteIfNotDeletedEntityAsync(id, cancellationToken);
        }
    }
}
