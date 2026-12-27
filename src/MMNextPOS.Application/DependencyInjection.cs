using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;

using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.Application.Services;

namespace MMNextPOS.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(this IServiceCollection services, IConfiguration configuration)
        {
            // Configure connection string options
            services.Configure<ConnectionStringOptions>(configuration.GetSection(ConnectionStringOptions.SectionName));

            // Register UnitOfWork as scoped (per request/operation)
            services.AddScoped<IUnitOfWork>(sp =>
            {
                var options = sp.GetRequiredService<IOptions<ConnectionStringOptions>>();
                return new MySqlUnitOfWork(options.Value.Default);
            });

            // Register infrastructure repositories as scoped services
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IProductRepository, MMNextPOS.Infrastructure.Repositories.ProductRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IProductLocationStockRepository, MMNextPOS.Infrastructure.Repositories.ProductLocationStockRepository>();
            services.AddScoped<ISaleRepository, SaleRepository>();
            services.AddScoped<ISaleDetailRepository, SaleDetailRepository>();
            services.AddScoped<ICustomerRepository, CustomerRepository>();
            services.AddScoped<ICategoryRepository, CategoryRepository>();
            services.AddScoped<IUnitRepository, UnitRepository>();
            services.AddScoped<IGroupRepository, GroupRepository>();
            services.AddScoped<ICurrencyRepository, CurrencyRepository>();
            services.AddScoped<ITaxRepository, TaxRepository>();
            services.AddScoped<IDiscountRepository, DiscountRepository>();
            services.AddScoped<ILocationRepository, LocationRepository>();
            services.AddScoped<ICompanyRepository, CompanyRepository>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<IRoleRepository, RoleRepository>();
            services.AddScoped<IUserRoleRepository, UserRoleRepository>();
            services.AddScoped<IMenuRoleRepository, MenuRoleRepository>();
            services.AddScoped<ISupplierRepository, SupplierRepository>();
            services.AddScoped<ISaleTempRepository, SaleTempRepository>();
            services.AddScoped<ISaleTempDetailRepository, SaleTempDetailRepository>();
            services.AddScoped<IEmailSettingRepository, EmailSettingRepository>();
            services.AddScoped<IInvoiceRepository, InvoiceRepository>();
            services.AddScoped<ISalesReturnRepository, SalesReturnRepository>();
            services.AddScoped<ISalesReturnDetailRepository, SalesReturnDetailRepository>();
            services.AddScoped<IPurchaseRepository, PurchaseRepository>();
            services.AddScoped<IPurchaseDetailRepository, PurchaseDetailRepository>();
            services.AddScoped<IPurchaseReturnRepository, PurchaseReturnRepository>();
            services.AddScoped<IPurchaseReturnDetailRepository, PurchaseReturnDetailRepository>();
            services.AddScoped<IJournalVoucherRepository, JournalVoucherRepository>();
            services.AddScoped<IJournalVoucherDetailRepository, JournalVoucherDetailRepository>();
            services.AddScoped<IJournalVoucherService, JournalVoucherService>();
            services.AddScoped<IStockMovementRepository, StockMovementRepository>();
            services.AddScoped<IStockMovementDetailRepository, StockMovementDetailRepository>();
            services.AddScoped<IAssemblyRepository, AssemblyRepository>();
            services.AddScoped<IAssemblyDetailRepository, AssemblyDetailRepository>();
            services.AddScoped<IStockTransferRepository, StockTransferRepository>();
            services.AddScoped<IStockTransferDetailRepository, StockTransferDetailRepository>();
            services.AddScoped<IStarCashFlowReportRepository, StarCashFlowReportRepository>();
            services.AddScoped<IStarProfitLossReportRepository, StarProfitLossReportRepository>();
            services.AddScoped<IStarStockBalanceReportRepository, StarStockBalanceReportRepository>();
            services.AddScoped<IStarReorderReportRepository, StarReorderReportRepository>();
            services.AddScoped<IStarOutstandingReportRepository, StarOutstandingReportRepository>();
            services.AddScoped<IStarSalePriceTransferRepository, StarSalePriceTransferRepository>();
            services.AddScoped<IStarStockTransferReceivedRepository, StarStockTransferReceivedRepository>();
            services.AddScoped<IIssueHeaderRepository, IssueHeaderRepository>();
            services.AddScoped<ILicenseInfoRepository, LicenseInfoRepository>();
            services.AddScoped<IDeviceRequestRepository, DeviceRequestRepository>();
            services.AddScoped<IPcClientRepository, PcClientRepository>();
            services.AddScoped<IMobileClientRepository, MobileClientRepository>();
            services.AddScoped<IAppInfoRepository, AppInfoRepository>();
            services.AddScoped<IPCUpdateRepository, PCUpdateRepository>();
            services.AddScoped<IClientUpdateRequestRepository, ClientUpdateRequestRepository>();
            services.AddScoped<IReportMenusRepository, ReportMenusRepository>();
            services.AddScoped<IThemeRepository, ThemeRepository>();
            services.AddScoped<ILanguageRepository, LanguageRepository>();
            services.AddScoped<IPrinterSettingRepository, PrinterSettingRepository>();
            services.AddScoped<IRemoteWarehouseRepository, RemoteWarehouseRepository>();
            services.AddScoped<IChangeDateLogRepository, ChangeDateLogRepository>();
            services.AddScoped<ICustomerOutstandingRepository, CustomerOutstandingRepository>();
            services.AddScoped<ISupplierOutstandingRepository, SupplierOutstandingRepository>();
            services.AddScoped<IPaymentRepository, PaymentRepository>();

            // Admin/Cross-cutting repositories
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISystemSettingRepository, MMNextPOS.Infrastructure.Repositories.SystemSettingRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IBackupSettingRepository, MMNextPOS.Infrastructure.Repositories.BackupSettingRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IDataMigrationRepository, MMNextPOS.Infrastructure.Repositories.DataMigrationRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IVerificationCodeRepository, MMNextPOS.Infrastructure.Repositories.VerificationCodeRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISuperAdminLogRepository, MMNextPOS.Infrastructure.Repositories.SuperAdminLogRepository>();

            // Receipt/Voucher repositories
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISaleReceiptRepository, MMNextPOS.Infrastructure.Repositories.SaleReceiptRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISaleReceiptDetailRepository, MMNextPOS.Infrastructure.Repositories.SaleReceiptDetailRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IPurchaseReceiptRepository, MMNextPOS.Infrastructure.Repositories.PurchaseReceiptRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IPurchaseReceiptDetailRepository, MMNextPOS.Infrastructure.Repositories.PurchaseReceiptDetailRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IPaymentVoucherRepository, MMNextPOS.Infrastructure.Repositories.PaymentVoucherRepository>();

            // Phase 4: Serial/Batch tracking repositories
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISerialNumberRepository, MMNextPOS.Infrastructure.Repositories.SerialNumberRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISerialBatchRepository, MMNextPOS.Infrastructure.Repositories.SerialBatchRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.ISerialTrackingRepository, MMNextPOS.Infrastructure.Repositories.SerialTrackingRepository>();

            // Register MigrationRunner as scoped (uses IUnitOfWork which is scoped)
            services.AddScoped<IMigrationRunner, MigrationRunner>();

            // Register DatabaseInitializer as scoped (depends on IMigrationRunner which is scoped)
            services.AddScoped<DatabaseInitializer>();

            // Register application services
            services.AddScoped<Services.ISalesService, Services.SalesService>();
            services.AddScoped<Services.ICustomerService, Services.CustomerService>();
            services.AddScoped<Services.IProductService, Services.ProductService>();
            services.AddScoped<Services.ICategoryService, Services.CategoryService>();
            services.AddScoped<Services.IUnitService, Services.UnitService>();
            services.AddScoped<Services.IGroupService, Services.GroupService>();
            services.AddScoped<Services.ICurrencyService, Services.CurrencyService>();
            services.AddScoped<Services.ITaxService, Services.TaxService>();
            services.AddScoped<Services.IDiscountService, Services.DiscountService>();
            services.AddScoped<Services.ILocationService, Services.LocationService>();
            services.AddScoped<Services.ICompanyService, Services.CompanyService>();
            services.AddScoped<Services.IUserService, Services.UserService>();
            services.AddScoped<Services.IUserSession, Services.UserSession>();
            services.AddScoped<MMNextPOS.Domain.Models.ITenantContext, MMNextPOS.Domain.Models.TenantContext>();
            services.AddScoped<Services.IAiProvider, Services.NullAiProvider>();
            services.AddScoped<Services.IDemandForecastService, Services.DemandForecastService>();
            services.AddScoped<Services.ISalePlanService, Services.SalePlanService>();
            services.AddScoped<Services.IAnomalyDetectionService, Services.AnomalyDetectionService>();
            services.AddScoped<Services.ICustomerSegmentationService, Services.CustomerSegmentationService>();
            services.AddScoped<Services.IAssistantReportTool, Services.TopProductsAssistantTool>();
            services.AddScoped<Services.IAssistantReportTool, Services.SalesSummaryAssistantTool>();
            services.AddScoped<Services.IAssistantReportTool, Services.LowStockAssistantTool>();
            services.AddScoped<Services.IAssistantReportTool, Services.SlowMovingAssistantTool>();
            services.AddScoped<Services.IAssistantReportTool, Services.OutstandingAssistantTool>();
            services.AddScoped<Services.IAssistantReportTool, Services.CustomerSegmentsAssistantTool>();
            services.AddScoped<Services.IBurmeseAssistantService, Services.BurmeseAssistantService>();
            services.AddScoped<ITenantActivationCodeRepository, TenantActivationCodeRepository>();
            services.AddScoped<ISyncOutboxRepository, SyncOutboxRepository>();
            services.AddScoped<Services.ITenantProvisioningService, Services.TenantProvisioningService>();
            services.AddScoped<Services.IFirstRunSetupService, Services.FirstRunSetupService>();
            services.AddScoped<Services.ISyncOutboxService, Services.SyncOutboxService>();
            services.Configure<Services.SyncOptions>(configuration.GetSection(Services.SyncOptions.SectionName));
            services.AddScoped<Services.ISyncTransport, Services.HttpSyncTransport>();
            services.AddScoped<Services.ISyncWorkerService, Services.SyncWorkerService>();
            services.AddScoped<Services.IRoleService, Services.RoleService>();
            services.AddScoped<Services.IUserRoleService, Services.UserRoleService>();
            services.AddScoped<Services.IMenuRoleService, Services.MenuRoleService>();
            services.AddScoped<Services.ISupplierService, Services.SupplierService>();
            services.AddScoped<Services.ISaleTempService, Services.SaleTempService>();
            services.AddScoped<Services.ISaleTempDetailService, Services.SaleTempDetailService>();
            services.AddScoped<Services.IEmailSettingService, Services.EmailSettingService>();
            services.AddScoped<Services.IInvoiceService, Services.InvoiceService>();
            services.AddScoped<Services.ISalesReturnService, Services.SalesReturnService>();
            services.AddScoped<Services.ISalesReturnDetailService, Services.SalesReturnDetailService>();
            services.AddScoped<Services.IPurchaseService, Services.PurchaseService>();
            services.AddScoped<Services.IPaymentService, Services.PaymentService>();
            services.AddScoped<Services.IPurchaseDetailService, Services.PurchaseDetailService>();
            services.AddScoped<Services.IPurchaseReturnService, Services.PurchaseReturnService>();
            services.AddScoped<Services.IInventoryService, Services.InventoryService>();
            services.AddScoped<Services.ISettingService, Services.SettingService>();
            services.AddScoped<Services.ILicenseInfoService, Services.LicenseInfoService>();
            services.AddSingleton<Services.IDeviceFingerprintService, Services.DeviceFingerprintService>();
            services.AddScoped<Services.ILicenseGuard, Services.LicenseGuard>();
            services.AddScoped<Services.IReportService, Services.ReportService>();
            services.AddScoped<Services.ISalePrintService, Services.SalePrintService>();

            // Theme & Language services
            services.AddScoped<Services.IThemeService, Services.ThemeService>();
            services.AddScoped<Services.ILanguageService, Services.LanguageService>();
            services.AddScoped<Services.IPrinterSettingService, Services.PrinterSettingService>();
            // Device integration: ESC/POS receipt routing + scanner settings.
            // The file transport is the dry-run default; the WinForms host
            // overrides it with the Windows spooler RAW transport.
            services.AddScoped<Services.IRawPrinterTransport, Services.FileRawPrinterTransport>();
            services.AddScoped<Services.IReceiptPrintRouter, Services.ReceiptPrintRouter>();
            services.AddScoped<Services.IScannerSettingsService, Services.ScannerSettingsService>();
            services.AddScoped<Services.ISalePriceHistoryService, Services.SalePriceHistoryService>();
            services.AddScoped<Services.IRemoteWarehouseService, Services.RemoteWarehouseService>();
            services.AddSingleton<Services.ITranslationService, Services.TranslationService>();

            // Receipt/Voucher services
            services.AddScoped<Services.ISaleReceiptService, Services.SaleReceiptService>();
            services.AddScoped<Services.IPurchaseReceiptService, Services.PurchaseReceiptService>();
            services.AddScoped<Services.IPaymentVoucherService, Services.PaymentVoucherService>();

            // Phase 2: Sales hardening — atomic stock reservation, stock-movement audit, invoice numbering, customer outstanding
            services.AddScoped<Services.IStockMovementService, Services.StockMovementService>();
            services.AddScoped<Services.IInvoiceNumberGenerator, Services.DbInvoiceNumberGenerator>();
            services.AddScoped<Services.IReturnNumberGenerator, Services.DbReturnNumberGenerator>();
            services.AddScoped<Services.IOutstandingService, Services.OutstandingService>();

            // Phase 2b: IAuditService is consumed by ISalesService (and the various
            // supporting services it composes). It must be registered so the DI
            // container can resolve ISalesService. Phase 2 introduced the dependency
            // but missed the registration; the audit-failure integration test in
            // SalesServiceIntegrationTests surfaces this.
            services.AddScoped<Services.IAuditService, Services.AuditService>();

            // Tax rate service for automatic tax calculation by customer type/jurisdiction
            services.AddScoped<Services.ITaxRateService, Services.TaxRateService>();

            // Phase 4: Inventory/Warehouse/Starman services
            services.AddScoped<Services.ISerialNumberService, Services.SerialNumberService>();
            services.AddScoped<Services.IBarcodeService, Services.BarcodeService>();
            services.AddScoped<Services.IStockTransferService, Services.StockTransferService>();
            services.AddScoped<Services.IAssemblyService, Services.AssemblyService>();
            services.AddScoped<Services.IStarSalePriceTransferService, Services.StarSalePriceTransferService>();
            services.AddScoped<Services.IStarStockTransferReceivedService, Services.StarStockTransferReceivedService>();
            services.AddScoped<Services.ExpiryManagementService>(); // Phase 3c: Expiry management

            // Phase 5: Dashboard service. DashboardService consumes
            // IRepository<DashboardWidget> directly; GenericRepository<T>
            // needs a table name, so an open-generic registration cannot
            // construct it - register the concrete repository for both
            // the specific interface and IRepository<DashboardWidget>.
            services.AddScoped<IDashboardWidgetRepository, DashboardWidgetRepository>();
            services.AddScoped<MMNextPOS.Infrastructure.Repositories.IRepository<MMNextPOS.Domain.Models.DashboardWidget>>(
                sp => sp.GetRequiredService<IDashboardWidgetRepository>());
            services.AddScoped<Services.IDashboardService, Services.DashboardService>();

            // Phase 6: Database utilities
            services.AddScoped<Services.IConnectionTestService>(sp =>
            {
                var options = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<MMNextPOS.Infrastructure.ConnectionStringOptions>>();
                var audit = sp.GetRequiredService<Services.IAuditService>();
                return new Services.ConnectionTestService(options.Value.Default, audit);
            });

            // Admin/Cross-cutting services
            services.AddScoped<Services.ISystemSettingService, Services.SystemSettingService>();
            services.AddScoped<Services.IBackupService, Services.BackupService>();
            services.AddScoped<Services.IDatabaseDumpService, Services.DatabaseDumpService>();
            services.AddScoped<Services.IMigrationService, Services.MigrationService>();
            services.AddScoped<Services.ISuperAdminService, Services.SuperAdminService>();
            services.AddScoped<Services.ITurnstileVerificationService, Services.CloudflareTurnstileVerificationService>();

            // DI audit fix: services/repositories with implementations that were
            // consumed (constructor injection / GetRequiredService) but never
            // registered, causing startup "No service for type ..." crashes
            // (first hit: IReportMenusService in ReportMenuInitializer).
            services.AddScoped<IDeviceInfoRepository, DeviceInfoRepository>();
            services.AddScoped<IExpenseRepository, ExpenseRepository>();
            services.AddScoped<IExpenseTypeRepository, ExpenseTypeRepository>();
            services.AddScoped<ILinkedStockRepository, LinkedStockRepository>();
            services.AddScoped<IRegistrationRepository, RegistrationRepository>();
            services.AddScoped<ISalePriceHistoryRepository, SalePriceHistoryRepository>();
            services.AddScoped<Services.IReportMenusService, Services.ReportMenusService>();
            services.AddScoped<Services.IMainNavigationService, Services.MainNavigationService>();
            services.AddScoped<Services.IExpenseService, Services.ExpenseService>();
            services.AddScoped<Services.IExpenseTypeService, Services.ExpenseTypeService>();
            services.AddScoped<Services.IExpenseSummaryService, Services.ExpenseSummaryService>();
            services.AddScoped<Services.IAppInfoService, Services.AppInfoService>();
            services.AddScoped<Services.IDeviceRequestService, Services.DeviceRequestService>();
            services.AddScoped<Services.IMobileClientService, Services.MobileClientService>();
            services.AddScoped<Services.IPcClientService, Services.PcClientService>();
            services.AddScoped<Services.IPCUpdateService, Services.PCUpdateService>();
            services.AddScoped<Services.IIssueHeaderService, Services.IssueHeaderService>();
            services.AddScoped<Services.IPurchaseReportService, Services.PurchaseReportService>();
            services.AddScoped<Services.ISalesReportService, Services.SalesReportService>();

            // Phase C: payment QR (manual confirm), e-receipt share, auto-update check
            services.Configure<Services.PaymentQrOptions>(configuration.GetSection(Services.PaymentQrOptions.SectionName));
            services.AddScoped<Services.IPaymentQrService, Services.PaymentQrService>();
            services.AddScoped<Services.IEReceiptShareService, Services.EReceiptShareService>();
            services.Configure<Services.UpdateOptions>(configuration.GetSection(Services.UpdateOptions.SectionName));
            services.AddScoped<Services.IAutoUpdateService, Services.AutoUpdateService>();

            // POS standards: split tender, cash shift X/Z, stocktake, loyalty,
            // unit conversion, granular permissions/PIN, customer display.
            services.AddScoped<ICashShiftRepository, CashShiftRepository>();
            services.AddScoped<ICashMovementRepository, CashMovementRepository>();
            services.AddScoped<IStocktakeRepository, StocktakeRepository>();
            services.AddScoped<IStocktakeLineRepository, StocktakeLineRepository>();
            services.AddScoped<ILoyaltyTransactionRepository, LoyaltyTransactionRepository>();
            services.AddScoped<Services.ISplitPaymentService, Services.SplitPaymentService>();
            services.AddScoped<Services.ICashShiftService, Services.CashShiftService>();
            services.AddScoped<Services.IStocktakeService, Services.StocktakeService>();
            services.AddScoped<Services.ILoyaltyService, Services.LoyaltyService>();
            services.AddScoped<Services.IUnitConversionService, Services.UnitConversionService>();
            services.AddScoped<Services.IPosSecurityService, Services.PosSecurityService>();
            services.AddScoped<Services.ICustomerDisplayService, Services.CustomerDisplayService>();
            // POS standards UI wiring: PIN login / manager approval, payment breakdown report.
            services.AddScoped<Services.IPosAuthService, Services.PosAuthService>();
            services.AddScoped<Services.IPaymentBreakdownService, Services.PaymentBreakdownService>();

            return services;
        }
    }
}
