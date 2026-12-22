using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Reports.Engine;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// WinForms-specific ReportService on the native template engine
    /// (Reports/REPORTS-MIGRATION.md). No DevExpress dependency.
    /// </summary>
    public class WinFormsReportService : IReportService
    {
        private readonly IReportMenusRepository _reportMenuRepo;
        private readonly IAuditService _auditService;
        private readonly IServiceProvider _serviceProvider;

        public WinFormsReportService(
            IReportMenusRepository reportMenuRepo,
            IAuditService auditService,
            IServiceProvider serviceProvider)
        {
            _reportMenuRepo = reportMenuRepo ?? throw new ArgumentNullException(nameof(reportMenuRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        }

        // Report Menus
        public Task<ReportMenus?> GetReportMenuByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _reportMenuRepo.GetByIdAsync(id, cancellationToken);
        }

        public async Task<IReadOnlyList<ReportMenus>> GetReportMenusAsync(bool includeReportsOnly = false, CancellationToken cancellationToken = default)
        {
            var all = await _reportMenuRepo.GetAllAsync(cancellationToken);
            if (includeReportsOnly)
            {
                return all.Where(r => r.IsReport).OrderBy(r => r.DisplayOrder).ToList();
            }
            return all.OrderBy(r => r.DisplayOrder).ToList();
        }

        public async Task<ReportMenus> AddReportMenuAsync(ReportMenus reportMenu, CancellationToken cancellationToken = default)
        {
            var result = await _reportMenuRepo.AddAsync(reportMenu, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(ReportMenus), result.Id, "Create", null, result, 1, "System", $"Created report menu {result.Code} - {result.Name}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateReportMenuAsync(ReportMenus reportMenu, CancellationToken cancellationToken = default)
        {
            var existing = await _reportMenuRepo.GetByIdAsync(reportMenu.Id, cancellationToken).ConfigureAwait(false);
            await _reportMenuRepo.UpdateAsync(reportMenu, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(ReportMenus), reportMenu.Id, "Update", existing, reportMenu, 1, "System", $"Updated report menu {reportMenu.Code} - {reportMenu.Name}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteReportMenuAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _reportMenuRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _reportMenuRepo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(ReportMenus), id, "Delete", existing, null, 1, "System", $"Deleted report menu {existing?.Code ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

        // Starman Reports - delegate to base implementation
        public Task<StarCashFlowReport?> GetCashFlowReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarCashFlowReport?>(null);
        public Task<IReadOnlyList<StarCashFlowReport>> GetCashFlowReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarCashFlowReport>>(new List<StarCashFlowReport>());
        public Task<StarProfitLossReport?> GetProfitLossReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarProfitLossReport?>(null);
        public Task<IReadOnlyList<StarProfitLossReport>> GetProfitLossReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarProfitLossReport>>(new List<StarProfitLossReport>());
        public Task<StarStockBalanceReport?> GetStockBalanceReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarStockBalanceReport?>(null);
        public Task<IReadOnlyList<StarStockBalanceReport>> GetStockBalanceReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarStockBalanceReport>>(new List<StarStockBalanceReport>());
        public Task<MMNextPOS.Domain.Models.StarReorderReport?> GetReorderReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<MMNextPOS.Domain.Models.StarReorderReport?>(null);
        public Task<IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>> GetReorderReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>>(new List<MMNextPOS.Domain.Models.StarReorderReport>());
        public Task<StarOutstandingReport?> GetOutstandingReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarOutstandingReport?>(null);
        public Task<IReadOnlyList<StarOutstandingReport>> GetOutstandingReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarOutstandingReport>>(new List<StarOutstandingReport>());

        // Generic Report Generation on the template engine. Report
        // layout files (.repx) are no longer loaded; known reports are
        // generated by their template classes (see ReportsViewerForm),
        // anything else gets a dynamic parameter summary document.
        public async Task<byte[]> GenerateReportAsync(string reportName, Dictionary<string, object> parameters, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            parameters ??= new Dictionary<string, object>();

            var menus = await _reportMenuRepo.GetAllAsync(cancellationToken);
            var menu = menus.FirstOrDefault(m => m.Code.Equals(reportName, StringComparison.OrdinalIgnoreCase) ||
                                                  m.Name.Equals(reportName, StringComparison.OrdinalIgnoreCase));

            return GenerateDynamicReport(menu?.Name ?? reportName, parameters);
        }

        // Spike: Minimal report generation methods
        public async Task<byte[]> GenerateSaleReceiptAsync(int saleId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Create report instance with DI services
            var report = new SaleReceiptReport(
                _serviceProvider.GetRequiredService<ISalesService>(),
                _serviceProvider.GetRequiredService<IProductService>(),
                _serviceProvider.GetRequiredService<ICustomerService>(),
                _serviceProvider.GetRequiredService<ITranslationService>());

            return await report.GenerateReceiptAsync(saleId, cancellationToken);
        }

        public async Task<byte[]> GenerateDailySaleSummaryAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Create report instance with DI services
            var report = new DailySaleSummaryReport(
                _serviceProvider.GetRequiredService<ISalesService>(),
                _serviceProvider.GetRequiredService<IProductService>(),
                _serviceProvider.GetRequiredService<ICustomerService>());

            return await report.GenerateSummaryAsync(reportDate, cancellationToken);
        }

        private static byte[] GenerateDynamicReport(string reportName, Dictionary<string, object> parameters)
        {
            var template = new TableTemplate(
                reportName,
                new[]
                {
                    new TableColumn("Parameter", 1.2f, ReportTextAlign.Left),
                    new TableColumn("Value", 2.2f, ReportTextAlign.Left)
                });
            var rows = parameters
                .Select(p => new TableRow(new string?[] { p.Key, p.Value?.ToString() ?? "N/A" }))
                .ToList();
            var document = new TableReportDocument(
                template,
                new[] { $"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}" },
                rows,
                null,
                new[] { $"Total parameters: {parameters.Count}" });
            return ReportPdf.ToPdfBytes(document);
        }

        /// <summary>
        /// Creates a report document by name. Template reports are
        /// constructed with their services by the caller (see
        /// ReportsViewerForm.ReportTypeMap), so there is no parameterless
        /// factory; unknown codes return null as before.
        /// </summary>
        public IReportDocument? CreateReport(string reportCode)
        {
            return null;
        }

        /// <summary>
        /// Generates a strongly-typed report by code with parameters.
        /// </summary>
        public Task<byte[]> GenerateReportByCodeAsync(string reportCode, Dictionary<string, object> parameters, CancellationToken cancellationToken = default)
        {
            var report = CreateReport(reportCode);
            if (report == null)
                throw new ArgumentException($"Unknown report code: {reportCode}");

            return Task.FromResult(ReportPdf.ToPdfBytes(report));
        }
    }
}
