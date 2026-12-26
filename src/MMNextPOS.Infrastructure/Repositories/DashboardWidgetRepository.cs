using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class DashboardWidgetRepository : GenericRepository<DashboardWidget>, IDashboardWidgetRepository
    {
        public DashboardWidgetRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "DashboardWidgets")
        {
        }
    }
}
