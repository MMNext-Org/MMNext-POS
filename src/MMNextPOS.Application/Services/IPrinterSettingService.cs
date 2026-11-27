using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for managing printer configurations.
    /// </summary>
    public interface IPrinterSettingService
    {
        Task<PrinterSetting?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<PrinterSetting?> GetByCodeAsync(string code, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PrinterSetting>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PrinterSetting>> GetActiveAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<PrinterSetting>> GetByDocumentTypeAsync(string documentType, CancellationToken cancellationToken = default);
        Task<PrinterSetting?> GetDefaultAsync(string documentType, CancellationToken cancellationToken = default);
        Task<PrinterSetting> AddAsync(PrinterSetting printerSetting, CancellationToken cancellationToken = default);
        Task UpdateAsync(PrinterSetting printerSetting, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);
        Task<bool> SetDefaultAsync(int id, CancellationToken cancellationToken = default);
    }
}
