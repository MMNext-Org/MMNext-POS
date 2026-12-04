using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using StarReorderReportModel = MMNextPOS.Domain.Models.StarReorderReport;
using StarReorderReportView = MMNextPOS.WinForms.Reports.StarReorderReport;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// WinForms-specific ReportService with DevExpress XtraReport generation.
    /// </summary>
    public class WinFormsReportService : IReportService
    {
        private readonly IReportMenusRepository _reportMenuRepo;
        private readonly IAuditService _auditService;
        private readonly IServiceProvider _serviceProvider;
        private readonly IMenuRoleService _menuRoleService;
        private readonly IUserSession _userSession;

        public WinFormsReportService(
            IReportMenusRepository reportMenuRepo,
            IAuditService auditService,
            IServiceProvider serviceProvider,
            IMenuRoleService menuRoleService,
            IUserSession userSession)
        {
            _reportMenuRepo = reportMenuRepo ?? throw new ArgumentNullException(nameof(reportMenuRepo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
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
            var all = await _reportMenuRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (includeReportsOnly)
            {
                var reports = all.Where(r => r.IsReport).ToList();
                if (!reports.Any(IsPurchaseReturnReportMenu))
                {
                    // ဒေတာဘေ့စ်တွင် မီနူးမှတ်တမ်းအသစ် ထည့်ရန်မလိုဘဲ ဤ built-in အစီရင်ခံစာကို အသုံးပြုနိုင်စေသည်။
                    reports.Add(new ReportMenus
                    {
                        Code = "PURCHASE_RETURN",
                        Name = "ဝယ်ယူပြန်အပ်မှု",
                        DisplayOrder = 15,
                        IsVisible = true,
                        IsReport = true
                    });
                }

                var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                return reports
                    .Where(report => CanViewReport(report, menuRoles))
                    .OrderBy(r => r.DisplayOrder)
                    .ToList();
            }
            return all.OrderBy(r => r.DisplayOrder).ToList();
        }

        private bool CanViewReport(ReportMenus reportMenu, IReadOnlyList<MenuRole> menuRoles)
        {
            if (!_userSession.IsAuthenticated || _userSession.Roles == null)
            {
                return false;
            }

            var roleIds = _userSession.Roles
                .Where(role => role.Id > 0 && role.IsActive && !role.IsDeleted)
                .Select(role => role.Id)
                .ToHashSet();
            if (roleIds.Count == 0)
            {
                return false;
            }

            var permissionCodes = GetReportPermissionCodes(reportMenu);
            return menuRoles.Any(permission =>
                !permission.IsDeleted
                && permission.CanView
                && roleIds.Contains(permission.RoleId)
                && permissionCodes.Contains(GetCanonicalReportCode(permission.MenuCode)));
        }

        private static HashSet<string> GetReportPermissionCodes(ReportMenus reportMenu)
        {
            var codes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(reportMenu.Code))
            {
                codes.Add(GetCanonicalReportCode(reportMenu.Code));
            }

            return codes;
        }

        private static string GetCanonicalReportCode(string? reportCode)
        {
            if (BuiltInReportRequestParser.TryResolveKind(reportCode, out var kind))
            {
                return GetCanonicalReportCode(kind);
            }

            return reportCode?.Trim() ?? string.Empty;
        }

        private static string GetCanonicalReportCode(BuiltInReportKind kind)
        {
            return kind switch
            {
                BuiltInReportKind.SaleReceipt => "SALE_RECEIPT",
                BuiltInReportKind.SaleInvoice => "SALE_INVOICE",
                BuiltInReportKind.DailySaleSummary => "DAILY_SALE_SUMMARY",
                BuiltInReportKind.PurchaseOrder => "PURCHASE_INVOICE",
                BuiltInReportKind.PurchaseReturn => "PURCHASE_RETURN",
                BuiltInReportKind.ProfitLoss => "PROFIT_LOSS",
                BuiltInReportKind.StarReorder => "STAR_REORDER",
                BuiltInReportKind.SalesHistory => "SALE_HISTORY",
                _ => string.Empty
            };
        }

        private static bool IsPurchaseReturnReportMenu(ReportMenus menu)
        {
            return BuiltInReportRequestParser.TryResolveKind(menu.Code, out var codeKind)
                && codeKind == BuiltInReportKind.PurchaseReturn;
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

        // Starman Reports - delegate to base implementation
        public Task<StarCashFlowReport?> GetCashFlowReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarCashFlowReport?>(null);
        public Task<IReadOnlyList<StarCashFlowReport>> GetCashFlowReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarCashFlowReport>>(new List<StarCashFlowReport>());
        public async Task<StarProfitLossReport?> GetProfitLossReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("PROFIT_LOSS", cancellationToken).ConfigureAwait(false);
            return await _serviceProvider.GetRequiredService<IReportService>()
                .GetProfitLossReportAsync(id, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarProfitLossReport>> GetProfitLossReportsAsync(int locationId, DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("PROFIT_LOSS", cancellationToken).ConfigureAwait(false);
            return await _serviceProvider.GetRequiredService<IReportService>()
                .GetProfitLossReportsAsync(locationId, fromDate, toDate, cancellationToken)
                .ConfigureAwait(false);
        }

        public Task<StarStockBalanceReport?> GetStockBalanceReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarStockBalanceReport?>(null);
        public Task<IReadOnlyList<StarStockBalanceReport>> GetStockBalanceReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarStockBalanceReport>>(new List<StarStockBalanceReport>());
        public async Task<StarReorderReportModel?> GetReorderReportAsync(int id, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STAR_REORDER", cancellationToken).ConfigureAwait(false);
            return await _serviceProvider.GetRequiredService<IReportService>()
                .GetReorderReportAsync(id, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<StarReorderReportModel>> GetReorderReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default)
        {
            await EnsureCanViewReportAsync("STAR_REORDER", cancellationToken).ConfigureAwait(false);
            return await _serviceProvider.GetRequiredService<IReportService>()
                .GetReorderReportsAsync(locationId, asOfDate, cancellationToken)
                .ConfigureAwait(false);
        }

        public Task<StarOutstandingReport?> GetOutstandingReportAsync(int id, CancellationToken cancellationToken = default) => Task.FromResult<StarOutstandingReport?>(null);
        public Task<IReadOnlyList<StarOutstandingReport>> GetOutstandingReportsAsync(int locationId, DateTime asOfDate, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<StarOutstandingReport>>(new List<StarOutstandingReport>());

        // Generic Report Generation with DevExpress XtraReports
        public async Task<byte[]> GenerateReportAsync(string reportName, Dictionary<string, object> parameters, CancellationToken cancellationToken = default)
        {
            var report = await CreatePopulatedReportAsync(reportName, parameters, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream();
            report.ExportToPdf(stream);
            return stream.ToArray();
        }

        // Spike: Minimal report generation methods
        public async Task<byte[]> GenerateSaleReceiptAsync(int saleId, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await EnsureCanViewReportAsync("SALE_RECEIPT", cancellationToken).ConfigureAwait(false);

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
            await EnsureCanViewReportAsync("DAILY_SALE_SUMMARY", cancellationToken).ConfigureAwait(false);

            // Create report instance with DI services
            var report = new DailySaleSummaryReport(
                _serviceProvider.GetRequiredService<ISalesService>(),
                _serviceProvider.GetRequiredService<IProductService>(),
                _serviceProvider.GetRequiredService<ICustomerService>());

            return await report.GenerateSummaryAsync(reportDate, cancellationToken);
        }

        private async Task EnsureCanViewReportAsync(string reportCode, CancellationToken cancellationToken)
        {
            var menus = await _reportMenuRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var reportMenu = FindReportMenu(reportCode, menus);
            if (reportMenu == null && BuiltInReportRequestParser.TryResolveKind(reportCode, out var kind))
            {
                reportMenu = new ReportMenus
                {
                    Code = GetCanonicalReportCode(kind),
                    IsReport = true
                };
            }

            if (reportMenu == null || !reportMenu.IsReport)
            {
                throw new NotSupportedException($"No data-backed report or configured layout is available for '{reportCode}'.");
            }

            await EnsureCanViewReportAsync(reportMenu, cancellationToken).ConfigureAwait(false);
        }

        private async Task EnsureCanViewReportAsync(ReportMenus reportMenu, CancellationToken cancellationToken)
        {
            var menuRoles = await _menuRoleService.GetAllAsync(cancellationToken).ConfigureAwait(false);
            if (!CanViewReport(reportMenu, menuRoles))
            {
                throw new UnauthorizedAccessException($"The current user is not allowed to view report '{reportMenu.Code}'.");
            }
        }

        private static ReportMenus? FindReportMenu(string reportCode, IEnumerable<ReportMenus> menus)
        {
            var exactMatch = menus.FirstOrDefault(menu =>
                string.Equals(menu.Code, reportCode, StringComparison.OrdinalIgnoreCase));
            if (exactMatch != null)
            {
                return exactMatch;
            }

            if (!BuiltInReportRequestParser.TryResolveKind(reportCode, out var requestedKind))
            {
                return null;
            }

            return menus.FirstOrDefault(menu =>
                BuiltInReportRequestParser.TryResolveKind(menu.Code, out var codeKind)
                && codeKind == requestedKind);
        }

        private XtraReport? LoadReportFromFile(string fileName)
        {
            try
            {
                // Try to load from embedded resources
                var assembly = typeof(WinFormsReportService).Assembly;
                var resourceName = $"MMNextPOS.WinForms.Reports.{fileName}";
                var stream = assembly.GetManifestResourceStream(resourceName);

                if (stream != null)
                {
                    var report = new XtraReport();
                    report.LoadLayout(stream);
                    return report;
                }

                // Try loading from file system
                var filePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Reports", fileName);
                if (File.Exists(filePath))
                {
                    var report = new XtraReport();
                    report.LoadLayout(filePath);
                    return report;
                }
            }
            catch (Exception)
            {
                // Log error in real implementation
            }
            return null;
        }

        /// <summary>
        /// Creates and populates a supported report, or loads a configured report layout.
        /// Unsupported report codes fail explicitly instead of returning a parameter-only PDF.
        /// </summary>
        public async Task<XtraReport> CreatePopulatedReportAsync(
            string reportCode,
            Dictionary<string, object> parameters,
            CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(reportCode);
            ArgumentNullException.ThrowIfNull(parameters);
            cancellationToken.ThrowIfCancellationRequested();

            var isBuiltInReport = BuiltInReportRequestParser.TryResolveKind(reportCode, out var kind);
            var menus = await _reportMenuRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var reportMenu = FindReportMenu(reportCode, menus);
            if (reportMenu == null && isBuiltInReport)
            {
                reportMenu = new ReportMenus
                {
                    Code = GetCanonicalReportCode(kind),
                    IsReport = true
                };
            }

            if (reportMenu == null || !reportMenu.IsReport)
            {
                throw new NotSupportedException($"No data-backed report or configured layout is available for '{reportCode}'.");
            }

            await EnsureCanViewReportAsync(reportMenu, cancellationToken).ConfigureAwait(false);

            if (!isBuiltInReport)
            {
                if (string.IsNullOrWhiteSpace(reportMenu.ReportFileName))
                {
                    throw new NotSupportedException($"No data-backed report or configured layout is available for '{reportCode}'.");
                }

                var configuredReport = LoadReportFromFile(reportMenu.ReportFileName);
                if (configuredReport == null)
                {
                    throw new InvalidOperationException($"The configured report layout '{reportMenu.ReportFileName}' could not be loaded.");
                }

                ApplyReportParameters(configuredReport, parameters);
                return configuredReport;
            }

            var request = BuiltInReportRequestParser.Parse(reportCode, parameters);
            var report = CreateReport(reportCode)
                ?? throw new InvalidOperationException($"Report factory could not create '{reportCode}'.");

            switch (request.Kind)
            {
                case BuiltInReportKind.SaleInvoice:
                case BuiltInReportKind.SaleReceipt:
                    var saleId = await ResolveSaleIdAsync(request, cancellationToken).ConfigureAwait(false);
                    if (report is SaleInvoiceReport invoiceReport)
                    {
                        await invoiceReport.PopulateAsync(saleId, cancellationToken).ConfigureAwait(false);
                    }
                    else if (report is SaleReceiptReport receiptReport)
                    {
                        await receiptReport.PopulateAsync(saleId, cancellationToken).ConfigureAwait(false);
                    }
                    break;
                case BuiltInReportKind.DailySaleSummary:
                    await ((DailySaleSummaryReport)report)
                        .PopulateAsync(request.ReportDate!.Value, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case BuiltInReportKind.SalesHistory:
                    await ((SaleHistoryReport)report)
                        .PopulateAsync(
                            request.FromDate ?? throw new InvalidOperationException("The sales history report requires a start date."),
                            request.ToDate ?? throw new InvalidOperationException("The sales history report requires an end date."),
                            cancellationToken: cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case BuiltInReportKind.ProfitLoss:
                    await ((ProfitLossReport)report)
                        .PopulateAsync(
                            request.LocationId ?? 0,
                            request.FromDate ?? throw new InvalidOperationException("The P&L report requires a start date."),
                            request.ToDate ?? throw new InvalidOperationException("The P&L report requires an end date."),
                            cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case BuiltInReportKind.StarReorder:
                    await ((StarReorderReportView)report)
                        .PopulateAsync(
                            request.LocationId ?? throw new InvalidOperationException("The reorder report requires a positive location ID."),
                            request.ReportDate ?? throw new InvalidOperationException("The reorder report requires an as-of date."),
                            cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case BuiltInReportKind.PurchaseOrder:
                    var purchaseId = await ResolvePurchaseIdAsync(request, cancellationToken).ConfigureAwait(false);
                    await ((PurchaseInvoiceReport)report)
                        .PopulateAsync(purchaseId, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                case BuiltInReportKind.PurchaseReturn:
                    var purchaseReturnId = request.PurchaseReturnId
                        ?? throw new ArgumentException("ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာအတွက် အပေါင်းကိန်းဖြစ်သော ID လိုအပ်ပါသည်။", nameof(parameters));
                    await ((PurchaseReturnReport)report)
                        .PopulateAsync(purchaseReturnId, cancellationToken)
                        .ConfigureAwait(false);
                    break;
                default:
                    throw new NotSupportedException($"No data-backed report is registered for code '{reportCode}'.");
            }

            return report;
        }

        private async Task<int> ResolveSaleIdAsync(BuiltInReportRequest request, CancellationToken cancellationToken)
        {
            if (request.SaleId.HasValue)
            {
                return request.SaleId.Value;
            }

            var saleReference = request.SaleReference
                ?? throw new ArgumentException("A sale ID or invoice number is required for this report.", nameof(request));
            var saleRepository = _serviceProvider.GetRequiredService<ISaleRepository>();
            var sale = int.TryParse(saleReference, out var saleId)
                ? await saleRepository.GetByIdAsync(saleId, cancellationToken).ConfigureAwait(false)
                : await saleRepository.GetByInvoiceNoAsync(saleReference, cancellationToken).ConfigureAwait(false);

            return sale?.Id ?? throw new KeyNotFoundException($"Sale '{saleReference}' was not found.");
        }

        private async Task<int> ResolvePurchaseIdAsync(BuiltInReportRequest request, CancellationToken cancellationToken)
        {
            if (request.PurchaseId.HasValue)
            {
                return request.PurchaseId.Value;
            }

            var purchaseOrderNumber = request.PurchaseReference
                ?? throw new ArgumentException("A purchase order ID or purchase order number is required for this report.", nameof(request));
            var purchaseRepository = _serviceProvider.GetRequiredService<IPurchaseRepository>();
            var purchase = int.TryParse(purchaseOrderNumber, out var purchaseId)
                ? await purchaseRepository.GetByIdAsync(purchaseId, cancellationToken).ConfigureAwait(false)
                : await purchaseRepository.GetByInvoiceNoAsync(purchaseOrderNumber, cancellationToken).ConfigureAwait(false);

            return purchase?.Id ?? throw new KeyNotFoundException($"Purchase order '{purchaseOrderNumber}' was not found.");
        }

        private static void ApplyReportParameters(XtraReport report, Dictionary<string, object> parameters)
        {
            foreach (var parameter in parameters)
            {
                var reportParameter = report.Parameters[parameter.Key];
                if (reportParameter != null)
                {
                    reportParameter.Value = parameter.Value;
                    reportParameter.Visible = false;
                }
            }
        }

        /// <summary>
        /// Creates a report instance by name using the factory pattern.
        /// </summary>
        private XtraReport? CreateReport(string reportCode)
        {
            if (!BuiltInReportRequestParser.TryResolveKind(reportCode, out var kind))
            {
                return null;
            }

            return kind switch
            {
                BuiltInReportKind.SaleInvoice => new SaleInvoiceReport(
                    _serviceProvider.GetRequiredService<ISalesService>(),
                    _serviceProvider.GetRequiredService<IProductService>(),
                    _serviceProvider.GetRequiredService<ICustomerService>(),
                    _serviceProvider.GetRequiredService<ISettingService>()),
                BuiltInReportKind.SaleReceipt => new SaleReceiptReport(
                    _serviceProvider.GetRequiredService<ISalesService>(),
                    _serviceProvider.GetRequiredService<IProductService>(),
                    _serviceProvider.GetRequiredService<ICustomerService>(),
                    _serviceProvider.GetRequiredService<ITranslationService>()),
                BuiltInReportKind.DailySaleSummary => new DailySaleSummaryReport(
                    _serviceProvider.GetRequiredService<ISalesService>(),
                    _serviceProvider.GetRequiredService<IProductService>(),
                    _serviceProvider.GetRequiredService<ICustomerService>()),
                BuiltInReportKind.SalesHistory => new SaleHistoryReport(
                    _serviceProvider.GetRequiredService<ISalesReportService>(),
                    _serviceProvider.GetRequiredService<IProductService>(),
                    _serviceProvider.GetRequiredService<ICustomerService>()),
                BuiltInReportKind.PurchaseOrder => new PurchaseInvoiceReport(
                    _serviceProvider.GetRequiredService<IPurchaseService>(),
                    _serviceProvider.GetRequiredService<IProductService>(),
                    _serviceProvider.GetRequiredService<ISupplierService>(),
                    _serviceProvider.GetRequiredService<ISettingService>()),
                BuiltInReportKind.PurchaseReturn => new PurchaseReturnReport(
                    _serviceProvider.GetRequiredService<IPurchaseReportService>()),
                BuiltInReportKind.ProfitLoss => new ProfitLossReport(
                    this,
                    _serviceProvider.GetRequiredService<ILocationService>()),
                BuiltInReportKind.StarReorder => new StarReorderReportView(
                    _serviceProvider.GetRequiredService<IReportService>()),
                _ => null
            };
        }

        /// <summary>
        /// Generates a strongly-typed report by code with parameters.
        /// </summary>
        public async Task<byte[]> GenerateReportByCodeAsync(string reportCode, Dictionary<string, object> parameters, CancellationToken cancellationToken = default)
        {
            var report = await CreatePopulatedReportAsync(reportCode, parameters, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            using var stream = new MemoryStream();
            report.ExportToPdf(stream);
            return stream.ToArray();
        }
    }
}
