using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PrinterSettingRepository : GenericRepository<PrinterSetting>, IPrinterSettingRepository
    {
        public PrinterSettingRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "PrinterSettings")
        {
        }
    }
}
