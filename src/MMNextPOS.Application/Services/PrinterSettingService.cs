using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Service for managing printer configurations (receipt, invoice, voucher, label, report).
    /// </summary>
    public class PrinterSettingService : IPrinterSettingService
    {
        private readonly IPrinterSettingRepository _repo;

        public PrinterSettingService(IPrinterSettingRepository repo)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
        }

        public Task<PrinterSetting> AddAsync(PrinterSetting printerSetting, CancellationToken cancellationToken = default)
            => _repo.AddAsync(printerSetting, cancellationToken);

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
            => _repo.DeleteAsync(id, cancellationToken);

        public Task<IReadOnlyList<PrinterSetting>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public async Task<IReadOnlyList<PrinterSetting>> GetActiveAsync(CancellationToken cancellationToken = default)
        {
            var all = await _repo.GetAllAsync(cancellationToken);
            return all.Where(p => p.IsActive && !p.IsDeleted).OrderBy(p => p.Name).ToList();
        }

        public Task<PrinterSetting?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public async Task<PrinterSetting?> GetByCodeAsync(string code, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(code))
                return null;

            var all = await _repo.GetAllAsync(cancellationToken);
            return all.FirstOrDefault(p => string.Equals(p.Code, code, StringComparison.OrdinalIgnoreCase));
        }

        public async Task<IReadOnlyList<PrinterSetting>> GetByDocumentTypeAsync(string documentType, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(documentType))
                return new List<PrinterSetting>();

            var all = await _repo.GetAllAsync(cancellationToken);
            return all
                .Where(p => p.IsActive && !p.IsDeleted && string.Equals(p.DocumentType, documentType, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.Name)
                .ToList();
        }

        public async Task<PrinterSetting?> GetDefaultAsync(string documentType, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(documentType))
                return null;

            var all = await _repo.GetAllAsync(cancellationToken);
            var matches = all
                .Where(p => p.IsActive && !p.IsDeleted && string.Equals(p.DocumentType, documentType, StringComparison.OrdinalIgnoreCase))
                .ToList();

            return matches.FirstOrDefault(p => p.IsDefault) ?? matches.FirstOrDefault();
        }

        public Task UpdateAsync(PrinterSetting printerSetting, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(printerSetting, cancellationToken);

        /// <summary>
        /// Marks the given configuration as the default for its document type and clears the
        /// flag from every other configuration of the same type.
        /// </summary>
        public async Task<bool> SetDefaultAsync(int id, CancellationToken cancellationToken = default)
        {
            var target = await _repo.GetByIdAsync(id, cancellationToken);
            if (target == null || target.IsDeleted)
                return false;

            var all = await _repo.GetAllAsync(cancellationToken);

            foreach (var printer in all.Where(p => p.IsDefault &&
                                                   !p.IsDeleted &&
                                                   string.Equals(p.DocumentType, target.DocumentType, StringComparison.OrdinalIgnoreCase) &&
                                                   p.Id != target.Id))
            {
                printer.IsDefault = false;
                printer.UpdatedAt = DateTime.UtcNow;
                await _repo.UpdateAsync(printer, cancellationToken);
            }

            if (!target.IsDefault)
            {
                target.IsDefault = true;
                target.UpdatedAt = DateTime.UtcNow;
                await _repo.UpdateAsync(target, cancellationToken);
            }

            return true;
        }
    }
}
