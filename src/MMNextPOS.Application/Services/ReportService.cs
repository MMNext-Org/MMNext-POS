using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class ReportService : IReportService
    {
        private readonly IReportMenusRepository _reportMenuRepo;
        private readonly IStarCashFlowReportRepository _cashFlowRepo;
        private readonly IStarProfitLossReportRepository _profitLossRepo;
        private readonly IStarStockBalanceReportRepository _stockBalanceRepo;
        private readonly IStarReorderReportRepository _reorderRepo;
        private readonly IStarOutstandingReportRepository _outstandingRepo;
        private readonly IAuditService _auditService;
        private readonly IMenuRoleService _menuRoleService;
        private readonly IUserSession _userSession;

        public ReportService(
            IReportMenusRepository reportMenuRepo,
            IStarCashFlowReportRepository cashFlowRepo,
            IStarProfitLossReportRepository profitLossRepo,
            IStarStockBalanceReportRepository stockBalanceRepo,
            IStarReorderReportRepository reorderRepo,
            IStarOutstandingReportRepository outstandingRepo,
            IAuditService auditService,
            IMenuRoleService menuRoleService,
            IUserSession userSession)
        {
            _reportMenuRepo = reportMenuRepo ?? throw new ArgumentNullException(nameof(reportMenuRepo));
            _cashFlowRepo = cashFlowRepo ?? throw new ArgumentNullException(nameof(cashFlowRepo));
            _profitLossRepo = profitLossRepo ?? throw new ArgumentNullException(nameof(profitLossRepo));
            _stockBalanceRepo = stockBalanceRepo ?? throw new ArgumentNullException(nameof(stockBalanceRepo));
            _reorderRepo = reorderRepo ?? throw new ArgumentNullException(nameof(reorderRepo));
            _outstandingRepo = outstandingRepo ?? throw new ArgumentNullException(nameof(outstandingRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _menuRoleService = menuRoleService ?? throw new ArgumentNullException(nameof(menuRoleService));
            _userSession = userSession ?? throw new ArgumentNullException(nameof(userSession));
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
            var currentUser = _userSession.CurrentUser;
            var result = await _reportMenuRepo.AddAsync(reportMenu, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(ReportMenus), result.Id, "Create", null, result, currentUser?.Id, currentUser?.Username, $"Created report menu {result.Code} - {result.Name}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateReportMenuAsync(ReportMenus reportMenu, CancellationToken cancellationToken = default)
        {
            var currentUser = _userSession.CurrentUser;
            var existing = await _reportMenuRepo.GetByIdAsync(reportMenu.Id, cancellationToken).ConfigureAwait(false);
            if (existing is null || existing.IsDeleted)
            {
                throw new KeyNotFoundException($"Report menu {reportMenu.Id} not found.");
            }

            if (!await _reportMenuRepo.UpdateIfNotDeletedAsync(reportMenu, cancellationToken).ConfigureAwait(false))
            {
                throw new KeyNotFoundException($"Report menu {reportMenu.Id} not found.");
            }

            await _auditService.LogAsync(nameof(ReportMenus), reportMenu.Id, "Update", existing, reportMenu, currentUser?.Id, currentUser?.Username, $"Updated report menu {reportMenu.Code} - {reportMenu.Name}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteReportMenuAsync(int id, CancellationToken cancellationToken = default)
        {
            var currentUser = _userSession.CurrentUser;
            var existing = await _reportMenuRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            if (existing is null || existing.IsDeleted)
            {
                throw new KeyNotFoundException($"Report menu {id} not found.");
            }

            if (!await _reportMenuRepo.DeleteIfNotDeletedAsync(id, cancellationToken).ConfigureAwait(false))
            {
                throw new KeyNotFoundException($"Report menu {id} not found.");
            }

            await _auditService.LogAsync(nameof(ReportMenus), id, "Delete", existing, null, currentUser?.Id, currentUser?.Username, $"Deleted report menu {existing.Code}", cancellationToken).ConfigureAwait(false);
        }

        // Starman Reports
        public async Task<StarCashFlowReport?> GetCashFlowReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("CASH_FLOW", cancellationToken).ConfigureAwait(false);
            return await _cashFlowRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarCashFlowReport>> GetCashFlowReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("CASH_FLOW", cancellationToken).ConfigureAwait(false);
            return await _cashFlowRepo.GetByLocationAndDateRangeAsync(locationId, fromDate, toDate, cancellationToken).ConfigureAwait(false);
        }

        public async Task<StarProfitLossReport?> GetProfitLossReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("PROFIT_LOSS", cancellationToken).ConfigureAwait(false);
            return await _profitLossRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarProfitLossReport>> GetProfitLossReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("PROFIT_LOSS", cancellationToken).ConfigureAwait(false);
            var all = await _profitLossRepo.GetAllAsync(cancellationToken);
            return all.Where(r => (locationId == 0 || r.LocationId == locationId)
                                  && r.FromDate.Date >= fromDate.Date
                                  && r.ToDate.Date <= toDate.Date)
                      .OrderBy(r => r.FromDate)
                      .ThenBy(r => r.LocationId)
                      .ToList();
        }

        public async Task<StarStockBalanceReport?> GetStockBalanceReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STOCK_BALANCE", cancellationToken).ConfigureAwait(false);
            return await _stockBalanceRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarStockBalanceReport>> GetStockBalanceReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STOCK_BALANCE", cancellationToken).ConfigureAwait(false);
            var all = await _stockBalanceRepo.GetAllAsync(cancellationToken);
            return all.Where(r => r.LocationId == locationId && r.LastMovementDate <= asOfDate)
                      .OrderBy(r => r.ProductName)
                      .ToList();
        }

        public async Task<StarReorderReport?> GetReorderReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STAR_REORDER", cancellationToken).ConfigureAwait(false);
            return await _reorderRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarReorderReport>> GetReorderReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STAR_REORDER", cancellationToken).ConfigureAwait(false);
            var all = await _reorderRepo.GetAllAsync(cancellationToken);
            // This snapshot table has no AsOfDate column, so CreatedAt is the available snapshot boundary.
            var asOfCalendarDate = asOfDate.Date;
            return all.Where(r => r.LocationId == locationId && (r.UpdatedAt ?? r.CreatedAt).Date <= asOfCalendarDate)
                      .OrderBy(r => r.ProductName)
                      .ToList();
        }

        public async Task<StarOutstandingReport?> GetOutstandingReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("OUTSTANDING", cancellationToken).ConfigureAwait(false);
            return await _outstandingRepo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarOutstandingReport>> GetOutstandingReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("OUTSTANDING", cancellationToken).ConfigureAwait(false);
            var all = await _outstandingRepo.GetAllAsync(cancellationToken);
            return all.Where(r => r.LocationId == locationId && r.AsOfDate <= asOfDate)
                      .OrderBy(r => r.PartyName)
                      .ToList();
        }

        // Generic Report Generation
        public async Task<byte[]> GenerateReportAsync(string reportName, Dictionary<string, object> parameters, CancellationToken cancellationToken = default)
        {
            await Task.CompletedTask;

            // Base implementation returns JSON representation
            var reportData = new
            {
                ReportName = reportName,
                GeneratedAt = DateTime.UtcNow,
                Parameters = parameters
            };

            var json = System.Text.Json.JsonSerializer.Serialize(reportData, new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true
            });

            return System.Text.Encoding.UTF8.GetBytes(json);
        }

        // Spike: Minimal report generation - not implemented in base Application layer
        // WinForms layer provides the DevExpress implementation
        public Task<byte[]> GenerateSaleReceiptAsync(int saleId, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("DevExpress report generation only available in WinForms layer. Use WinFormsReportService.");
        }

        public Task<byte[]> GenerateDailySaleSummaryAsync(DateTime reportDate, CancellationToken cancellationToken = default)
        {
            throw new NotImplementedException("DevExpress report generation only available in WinForms layer. Use WinFormsReportService.");
        }

        private async Task EnsureCanViewReportAsync(string reportCode, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_userSession.IsAuthenticated || _userSession.Roles is null)
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }

            var roleIds = _userSession.Roles
                .Where(role => role.Id > 0 && role.IsActive && !role.IsDeleted)
                .Select(role => role.Id)
                .ToHashSet();
            if (roleIds.Count == 0)
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }

            var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (!menuRoles.Any(permission =>
                    !permission.IsDeleted
                    && permission.CanView
                    && roleIds.Contains(permission.RoleId)
                    && string.Equals(permission.MenuCode, reportCode, StringComparison.OrdinalIgnoreCase)))
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportCode}'.");
            }
        }
    }
}
