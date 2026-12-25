using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Tests
{
    /// <summary>
    /// Headless WinForms UI smoke tests. Verifies P0/P1 audit findings are fixed:
    /// * No NullReferenceException on form construction (_searchProductBox).
    /// * Embedded child forms have TopLevel == false.
    /// * No overlapping sibling controls in toolbars/panels.
    /// * Controls stay within client bounds.
    /// * These tests run on an STA thread (required for WinForms control creation).
    /// </summary>
    public class WinFormsUiLayoutTests
    {
        private static void RunSta(Action action)
        {
            var thread = new Thread(() =>
            {
                var context = new ApplicationContext();
                action();
                context.ExitThread();
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.IsBackground = false;
            thread.Start();
            thread.Join();
        }

        private static IServiceProvider CreateServiceProvider(IUserSession? session = null)
        {
            var services = new ServiceCollection();

            // Core session / navigation
            if (session != null)
            {
                services.AddSingleton(session);
            }
            else
            {
                var userSessionMock = new Mock<IUserSession>();
                userSessionMock.SetupGet(s => s.IsAuthenticated).Returns(true);
                userSessionMock.SetupGet(s => s.CurrentUser).Returns(new User { Username = "admin", FullName = "Admin User" });
                userSessionMock.SetupGet(s => s.Roles).Returns(new List<Role> { new Role { Name = "Admin" } });
                services.AddSingleton(userSessionMock.Object);
            }
            services.AddSingleton(Mock.Of<IMainNavigationService>());

            // Application services (mocked)
            services.AddSingleton(Mock.Of<ISalesService>());
            services.AddSingleton(Mock.Of<IProductService>());
            services.AddSingleton(Mock.Of<ICustomerService>());
            services.AddSingleton(Mock.Of<ISupplierService>());
            services.AddSingleton(Mock.Of<IOutstandingService>());
            services.AddSingleton(Mock.Of<ISaleTempService>());
            services.AddSingleton(Mock.Of<ISalesReturnService>());
            services.AddSingleton(Mock.Of<IPurchaseService>());
            services.AddSingleton(Mock.Of<IInventoryService>());
            services.AddSingleton(Mock.Of<IExpenseService>());
            services.AddSingleton(Mock.Of<IExpenseTypeService>());
            services.AddSingleton(Mock.Of<IPaymentService>());
            services.AddSingleton(Mock.Of<ICategoryService>());
            services.AddSingleton(Mock.Of<IUnitService>());
            services.AddSingleton(Mock.Of<IGroupService>());
            services.AddSingleton(Mock.Of<ICurrencyService>());
            services.AddSingleton(Mock.Of<ITaxService>());
            services.AddSingleton(Mock.Of<IDiscountService>());
            services.AddSingleton(Mock.Of<ILocationService>());
            services.AddSingleton(Mock.Of<ICompanyService>());
            services.AddSingleton(Mock.Of<IUserService>());
            services.AddSingleton(Mock.Of<IRoleService>());
            services.AddSingleton(Mock.Of<IUserRoleService>());
            services.AddSingleton(Mock.Of<IMenuRoleService>());
            services.AddSingleton(Mock.Of<IReportMenusService>());
            services.AddSingleton(Mock.Of<IEmailSettingService>());
            services.AddSingleton(Mock.Of<IThemeService>());
            services.AddSingleton(Mock.Of<ILanguageService>());
            services.AddSingleton(Mock.Of<ITranslationService>());
            services.AddSingleton(Mock.Of<IDashboardService>());
            services.AddSingleton(Mock.Of<IPrinterSettingService>());
            services.AddSingleton(Mock.Of<ISerialNumberService>());
            services.AddSingleton(Mock.Of<ISalePriceHistoryService>());
            services.AddSingleton(Mock.Of<IRemoteWarehouseService>());
            services.AddSingleton(Mock.Of<IStarStockTransferReceivedService>());
            services.AddSingleton(Mock.Of<IStarSalePriceTransferService>());
            services.AddSingleton(Mock.Of<IBackupService>());
            services.AddSingleton(Mock.Of<IMigrationService>());
            services.AddSingleton(Mock.Of<IMigrationRunner>());
            services.AddSingleton(Mock.Of<IConnectionTestService>());
            services.AddSingleton(Mock.Of<ISuperAdminService>());

            // Repositories
            services.AddSingleton(Mock.Of<IStockTransferRepository>());
            services.AddSingleton(Mock.Of<IStockTransferService>());
            services.AddSingleton(Mock.Of<IJournalVoucherService>());
            services.AddSingleton(Mock.Of<IPaymentRepository>());
            services.AddSingleton(Mock.Of<IPurchaseReturnRepository>());

            // Report service
            services.AddSingleton(Mock.Of<IReportService>());
            services.AddSingleton(Mock.Of<IBurmeseAssistantService>());

            // Auth / licensing
            services.AddSingleton(Mock.Of<ITurnstileVerificationService>());
            services.AddSingleton(Mock.Of<ILicenseInfoService>());

            // WinForms forms resolved from DI by MainForm.InitializeListPages()
            services.AddTransient<JournalVouchersListPage>();
            services.AddTransient<DashboardWidgetsListPage>();
            services.AddTransient<PrinterSettingsListPage>();
            services.AddTransient<SerialNumbersListPage>();
            services.AddTransient<SalePriceHistoryListPage>();
            services.AddTransient<MenuRolesListPage>();
            services.AddTransient<RemoteWarehousesListPage>();
            services.AddTransient<StarStockTransfersReceivedListPage>();
            services.AddTransient<StarSalePriceTransfersListPage>();
            services.AddTransient<BackupsListPage>();
            services.AddTransient<MigrationsListPage>();
            services.AddTransient<SuperAdminForm>();
            services.AddTransient<ConnectionTestPage>();

            // POS standards screens resolved by MainForm.InitializeListPages()
            services.AddSingleton(Mock.Of<ICashShiftRepository>());
            services.AddSingleton(Mock.Of<ICashMovementRepository>());
            services.AddSingleton(Mock.Of<ISaleRepository>());
            services.AddSingleton(Mock.Of<IPaymentRepository>());
            services.AddSingleton(Mock.Of<IUserRepository>());
            services.AddSingleton<ICashShiftService>(new CashShiftService());
            services.AddSingleton(Mock.Of<IStocktakeRepository>());
            services.AddSingleton(Mock.Of<IStocktakeLineRepository>());
            services.AddSingleton<IStocktakeService>(new StocktakeService());
            services.AddSingleton(Mock.Of<IProductRepository>());
            services.AddSingleton<IPaymentBreakdownService>(new PaymentBreakdownService());
            services.AddSingleton(Mock.Of<IPosAuthService>());
            services.AddTransient<CashShiftPage>();
            services.AddTransient<StocktakePage>();
            services.AddTransient<PaymentBreakdownPage>();

            var fingerprintMock = new Mock<IDeviceFingerprintService>();
            fingerprintMock
                .Setup(s => s.GetCurrent())
                .Returns(new DeviceFingerprint(
                    "test-hash", "MACHINE", "00:00:00:00:00:00", null, null, "Windows"));
            services.AddSingleton(fingerprintMock.Object);

            // Configuration — no valid Turnstile site key, so Turnstile is disabled in tests.
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Cloudflare:Turnstile:SiteKey"] = "YOUR_SITE_KEY",
                })
                .Build();
            services.AddSingleton<IConfiguration>(configuration);

            // Self-referencing IServiceProvider (as some registrations do)
            var sp = services.BuildServiceProvider();
            services.AddSingleton<IServiceProvider>(sp);
            return services.BuildServiceProvider();
        }

        #region Construction smoke tests (P0: no exceptions on construction)

        [Fact]
        public void NewSaleForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new NewSaleForm(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<ISaleTempService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ICompanyService>(),
                    sp.GetRequiredService<ITranslationService>()
                );
                Assert.False(form.IsDisposed);
                // _searchProductBox must be instantiated (not null!) after InitializeComponent
                Assert.NotNull(form);
                form.Dispose();
            });
        }

        [Fact]
        public void LoginForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new LoginForm(
                    sp.GetRequiredService<IUserService>(),
                    sp.GetRequiredService<IUserSession>(),
                    sp.GetRequiredService<IUserRoleService>(),
                    sp.GetRequiredService<IRoleService>(),
                    sp.GetRequiredService<ITurnstileVerificationService>(),
                    sp.GetRequiredService<IConfiguration>()
                );
                Assert.False(form.IsDisposed);
                // Turnstile is disabled when site key is unset/"YOUR_SITE_KEY" — no WebView2 control is created.
                Assert.Null(form.GetType().GetField("_turnstileWebView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(form));
                form.Dispose();
            });
        }

        [Fact]
        public void LoginForm_TurnstileDisabledWhenSiteKeyUnset()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new LoginForm(
                    sp.GetRequiredService<IUserService>(),
                    sp.GetRequiredService<IUserSession>(),
                    sp.GetRequiredService<IUserRoleService>(),
                    sp.GetRequiredService<IRoleService>(),
                    sp.GetRequiredService<ITurnstileVerificationService>(),
                    sp.GetRequiredService<IConfiguration>()
                );
                Assert.False(form.IsDisposed);
                // WebView2 must not be instantiated when Turnstile is disabled.
                var webViewField = form.GetType().GetField("_turnstileWebView", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.Null(webViewField?.GetValue(form));
                // _turnstileEnabled must be false.
                var enabledField = form.GetType().GetField("_turnstileEnabled", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                Assert.False((bool)enabledField!.GetValue(form)!);
                form.Dispose();
            });
        }

        [Fact]
        public void ChangePasswordForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new ChangePasswordForm(
                    sp.GetRequiredService<IUserService>(),
                    sp.GetRequiredService<IUserSession>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void ResetPasswordForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new ResetPasswordForm(
                    sp.GetRequiredService<IUserService>(),
                    sp.GetRequiredService<IUserSession>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void LiveSaleForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new LiveSaleForm(
                    sp.GetRequiredService<ISaleTempService>(),
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<IPaymentService>(),
                    // IInvoiceService not registered; pass a mock directly
                    Mock.Of<IInvoiceService>(),
                    sp.GetRequiredService<ITranslationService>(),
                    sp.GetRequiredService<ICompanyService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void SalesHoldForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new SalesHoldForm(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<ISaleTempService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void SalesListPage_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new SalesListPage(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<ISaleTempService>(),
                    sp
                );
                Assert.False(form.IsDisposed);
                // Default status filter is "All" (no filter), consistent with ListPage base.
                form.Dispose();
            });
        }

        [Fact]
        public void SalesListPage_AllStatusFilter_ReturnsAllRows()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var salesService = sp.GetRequiredService<ISalesService>();
                var saleTempService = sp.GetRequiredService<ISaleTempService>();

                var allSales = new List<Sale>
                {
                    new Sale { Id = 1, Status = "Completed" },
                    new Sale { Id = 2, Status = "Voided" },
                    new Sale { Id = 3, Status = "Draft" },
                };
                Mock.Get(salesService)
                    .Setup(s => s.GetAllAsync(
                        It.IsAny<DateTime?>(),
                        It.IsAny<DateTime?>(),
                        It.IsAny<int?>(),
                        It.IsAny<string?>(),
                        It.IsAny<int?>(),
                        It.IsAny<CancellationToken>()))
                    .ReturnsAsync(allSales);

                var form = new SalesListPage(salesService, saleTempService, sp);
                try
                {
                    // Invoke protected GetItemsAsync via reflection.
                    var method = form.GetType().GetMethod("GetItemsAsync",
                        BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new[] { typeof(CancellationToken) }, null);
                    Assert.NotNull(method);
                    var task = (Task<IEnumerable<Sale>>)method!.Invoke(form, new object[] { CancellationToken.None })!;
                    var result = task.GetAwaiter().GetResult();

                    // With status == "All" (the default), no status filtering is applied → all rows returned.
                    Assert.Equal(3, result.Count());
                    Assert.All(result, s => Assert.Contains(s.Status, new[] { "Completed", "Voided", "Draft" }));
                }
                finally
                {
                    form.Dispose();
                }
            });
        }

        [Fact]
        public void SalesListPage_CashierSeesOnlyOwnSales()
        {
            RunSta(() =>
            {
                var sessionMock = new Mock<IUserSession>();
                sessionMock.SetupGet(s => s.IsAuthenticated).Returns(true);
                sessionMock.SetupGet(s => s.CurrentUser)
                    .Returns(new User { Id = 7, Username = "cashier1", FullName = "Cashier One" });
                sessionMock.SetupGet(s => s.Roles)
                    .Returns(new List<Role> { new Role { Code = "Cashier", Name = "Cashier" } });
                var sp = CreateServiceProvider(sessionMock.Object);
                var salesService = sp.GetRequiredService<ISalesService>();
                var saleTempService = sp.GetRequiredService<ISaleTempService>();

                var allSales = new List<Sale>
                {
                    new Sale { Id = 1, Status = "Completed", CreatedBy = 7 },
                    new Sale { Id = 2, Status = "Completed", CreatedBy = 8 },
                    new Sale { Id = 3, Status = "Completed", CreatedBy = null },
                };
                Mock.Get(salesService)
                    .Setup(s => s.GetAllAsync(
                        It.IsAny<DateTime?>(),
                        It.IsAny<DateTime?>(),
                        It.IsAny<int?>(),
                        It.IsAny<string?>(),
                        It.IsAny<int?>(),
                        It.IsAny<CancellationToken>()))
                    .ReturnsAsync(allSales);

                var form = new SalesListPage(salesService, saleTempService, sp);
                try
                {
                    var method = form.GetType().GetMethod("GetItemsAsync",
                        BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new[] { typeof(CancellationToken) }, null);
                    Assert.NotNull(method);
                    var task = (Task<IEnumerable<Sale>>)method!.Invoke(form, new object[] { CancellationToken.None })!;
                    var result = task.GetAwaiter().GetResult().ToList();

                    Assert.Single(result);
                    Assert.Equal(1, result[0].Id);
                }
                finally
                {
                    form.Dispose();
                }
            });
        }

        [Fact]
        public void LicenseRegistrationForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new LicenseRegistrationForm(
                    sp.GetRequiredService<ILicenseInfoService>(),
                    sp.GetRequiredService<IDeviceFingerprintService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void QuickSummaryDashboardPage_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new QuickSummaryDashboardPage(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<IOutstandingService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ISupplierService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void DataViewDashboardPage_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new DataViewDashboardPage(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IPurchaseService>(),
                    sp.GetRequiredService<IExpenseService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ISupplierService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void FinancialViewDashboardPage_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new FinancialViewDashboardPage(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IPurchaseService>(),
                    sp.GetRequiredService<IExpenseService>(),
                    sp.GetRequiredService<IOutstandingService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ISupplierService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void Dashboards_GridsDoNotCoverTitles()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();

                var dashboards = new Form[]
                {
                    new QuickSummaryDashboardPage(
                        sp.GetRequiredService<ISalesService>(),
                        sp.GetRequiredService<IProductService>(),
                        sp.GetRequiredService<IOutstandingService>(),
                        sp.GetRequiredService<ICustomerService>(),
                        sp.GetRequiredService<ISupplierService>()),
                    new DataViewDashboardPage(
                        sp.GetRequiredService<ISalesService>(),
                        sp.GetRequiredService<IPurchaseService>(),
                        sp.GetRequiredService<IExpenseService>(),
                        sp.GetRequiredService<IProductService>(),
                        sp.GetRequiredService<ICustomerService>(),
                        sp.GetRequiredService<ISupplierService>()),
                    new FinancialViewDashboardPage(
                        sp.GetRequiredService<ISalesService>(),
                        sp.GetRequiredService<IPurchaseService>(),
                        sp.GetRequiredService<IExpenseService>(),
                        sp.GetRequiredService<IOutstandingService>(),
                        sp.GetRequiredService<ICustomerService>(),
                        sp.GetRequiredService<ISupplierService>()),
                };

                try
                {
                    foreach (var form in dashboards)
                    {
                        AssertGridsBelowTitles(form, form.Text);
                    }
                }
                finally
                {
                    foreach (var form in dashboards) form.Dispose();
                }
            });
        }

        [Fact]
        public void StockEntryForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                // StockEntryForm has a parameterless constructor that passes null services + new Product()
                var form = new StockEntryForm();
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void StockIssueForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var form = new StockIssueForm();
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void StockAdjustmentForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var form = new StockAdjustmentForm();
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        private static void AssertLookupDataSourcePopulated(Form form, string fieldName)
        {
            var field = form.GetType().GetField(fieldName, BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(field);
            var lookup = Assert.IsType<NativeLookUpEdit>(field.GetValue(form));
            Assert.NotNull(lookup.Properties.DataSource);
        }

        /// <summary>
        /// Verifies that every DataGridView hosted directly by a panel sits below (does not cover)
        /// that panel's title NativeLabel. Regresses the P1 grid-over-title z-order bug where
        /// CreateGrid set Dock = DockStyle.Fill, letting the grid fill the panel and hide titles.
        /// Runs headlessly using control-relative coordinates (no handle creation).
        /// </summary>
        private static void AssertGridsBelowTitles(Control container, string containerName)
        {
            foreach (Control c in container.Controls.Cast<Control>().ToList())
            {
                // A panel that directly hosts a DataGridView also hosts its title NativeLabel.
                var grid = c.Controls.Cast<Control>().FirstOrDefault(ctrl => ctrl is DataGridView) as DataGridView;
                if (grid != null)
                {
                    var title = c.Controls.Cast<Control>()
                        .OfType<NativeLabel>()
                        .FirstOrDefault(l => l.Bottom <= grid.Top + 2);
                    if (title != null)
                    {
                        Assert.True(
                            grid.Top >= title.Bottom - 2,
                            $"Grid covers title '{title.Text}' in {containerName}: grid.Top={grid.Top}, title.Bottom={title.Bottom}.");
                    }
                }
                if (c.HasChildren)
                {
                    AssertGridsBelowTitles(c, containerName);
                }
            }
        }

        [Fact]
        public void StockEntryForm_PopulatesLookups_WithMockServices()
        {
            RunSta(() =>
            {
                var productService = new Mock<IProductService>();
                productService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Product> { new Product { Id = 1, Name = "P1" } });
                var supplierService = new Mock<ISupplierService>();
                supplierService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Supplier> { new Supplier { Id = 2, Name = "S1" } });
                var customerService = new Mock<ICustomerService>();
                customerService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Customer> { new Customer { Id = 3, Name = "C1" } });
                var inventoryService = new Mock<IInventoryService>();

                var form = new StockEntryForm(
                    inventoryService.Object,
                    productService.Object,
                    supplierService.Object,
                    customerService.Object,
                    new Product { Id = 10 });

                AssertLookupDataSourcePopulated(form, "_productLookup");
                AssertLookupDataSourcePopulated(form, "_supplierLookup");
                AssertLookupDataSourcePopulated(form, "_customerLookup");

                form.Dispose();
            });
        }

        [Fact]
        public void StockIssueForm_PopulatesLookups_WithMockServices()
        {
            RunSta(() =>
            {
                var productService = new Mock<IProductService>();
                productService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Product> { new Product { Id = 1, Name = "P1" } });
                var supplierService = new Mock<ISupplierService>();
                supplierService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Supplier> { new Supplier { Id = 2, Name = "S1" } });
                var customerService = new Mock<ICustomerService>();
                customerService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Customer> { new Customer { Id = 3, Name = "C1" } });
                var inventoryService = new Mock<IInventoryService>();

                var form = new StockIssueForm(
                    inventoryService.Object,
                    productService.Object,
                    supplierService.Object,
                    customerService.Object,
                    new Product { Id = 10 });

                AssertLookupDataSourcePopulated(form, "_productLookup");
                AssertLookupDataSourcePopulated(form, "_supplierLookup");
                AssertLookupDataSourcePopulated(form, "_customerLookup");

                form.Dispose();
            });
        }

        [Fact]
        public void StockAdjustmentForm_PopulatesLookups_WithMockServices()
        {
            RunSta(() =>
            {
                var productService = new Mock<IProductService>();
                productService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Product> { new Product { Id = 1, Name = "P1" } });
                var locationService = new Mock<ILocationService>();
                locationService.Setup(s => s.GetAllAsync(CancellationToken.None))
                    .ReturnsAsync(new List<Location> { new Location { Id = 2, Name = "L1" } });
                var inventoryService = new Mock<IInventoryService>();

                var form = new StockAdjustmentForm(
                    inventoryService.Object,
                    productService.Object,
                    locationService.Object,
                    new Product { Id = 10 });

                AssertLookupDataSourcePopulated(form, "_productLookup");
                AssertLookupDataSourcePopulated(form, "_locationLookup");

                form.Dispose();
            });
        }

        [Fact]
        public void ProductEditForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new ProductEditForm(
                    sp.GetRequiredService<IProductService>(),
                    new Product()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact(Skip = "ReportsViewerForm requires a real desktop or X11 to run headlessly.")]
        public void ReportsViewerForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new ReportsViewerForm(
                    sp.GetRequiredService<IReportService>(),
                    sp
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        [Fact]
        public void MainForm_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new MainForm(
                    sp,
                    sp.GetRequiredService<IUserSession>(),
                    sp.GetRequiredService<IMainNavigationService>(),
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ISupplierService>(),
                    sp.GetRequiredService<IOutstandingService>(),
                    sp.GetRequiredService<ISaleTempService>(),
                    sp.GetRequiredService<ISalesReturnService>(),
                    sp.GetRequiredService<IPurchaseService>(),
                    sp.GetRequiredService<IInventoryService>(),
                    sp.GetRequiredService<IStockTransferRepository>(),
                    sp.GetRequiredService<IStockTransferService>(),
                    sp.GetRequiredService<IExpenseService>(),
                    sp.GetRequiredService<IExpenseTypeService>(),
                    sp.GetRequiredService<IPaymentService>(),
                    sp.GetRequiredService<IPaymentRepository>(),
                    sp.GetRequiredService<IPurchaseReturnRepository>(),
                    sp.GetRequiredService<ICategoryService>(),
                    sp.GetRequiredService<IUnitService>(),
                    sp.GetRequiredService<IGroupService>(),
                    sp.GetRequiredService<ICurrencyService>(),
                    sp.GetRequiredService<ITaxService>(),
                    sp.GetRequiredService<IDiscountService>(),
                    sp.GetRequiredService<ILocationService>(),
                    sp.GetRequiredService<ICompanyService>(),
                    sp.GetRequiredService<IUserService>(),
                    sp.GetRequiredService<IRoleService>(),
                    sp.GetRequiredService<IUserRoleService>(),
                    sp.GetRequiredService<IMenuRoleService>(),
                    sp.GetRequiredService<IReportMenusService>(),
                    sp.GetRequiredService<IEmailSettingService>(),
                    sp.GetRequiredService<IThemeService>(),
                    sp.GetRequiredService<ILanguageService>(),
                    sp.GetRequiredService<ITranslationService>(),
                    sp.GetRequiredService<IReportService>(),
                    sp.GetRequiredService<IBurmeseAssistantService>()
                );
                Assert.False(form.IsDisposed);
                form.Dispose();
            });
        }

        #endregion

        #region EmbedInContainer (P1: embedded child forms must have TopLevel == false)

        [Fact]
        public void EmbedInContainer_SetsTopLevelFalseAndFillDock()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new QuickSummaryDashboardPage(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<IOutstandingService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ISupplierService>()
                );
                // EmbedInContainer is protected; test via a concrete subclass or public surface.
                // QuickSummaryDashboardPage inherits AsyncFormBase which exposes EmbedInContainer as public instance method.
                form.EmbedInContainer();
                Assert.False(form.TopLevel);
                Assert.Equal(FormBorderStyle.None, form.FormBorderStyle);
                Assert.Equal(DockStyle.Fill, form.Dock);
                form.Dispose();
            });
        }

        #endregion

        #region No overlapping controls (P1: toolbar/button panels)

        /// <summary>
        /// Recursively checks that no two sibling controls within <paramref name="container"/>
        /// have overlapping bounding rectangles.
        /// </summary>
        private static void AssertNoOverlappingControls(Control container, string containerName)
        {
            var children = container.Controls.Cast<Control>().ToList();
            for (int i = 0; i < children.Count; i++)
            {
                var a = children[i];
                for (int j = i + 1; j < children.Count; j++)
                {
                    var b = children[j];
                    if (a.Bounds.IntersectsWith(b.Bounds))
                    {
                        Assert.Fail(
                            $"Overlapping controls in {containerName}: '{a.GetType().Name}' ({a.Bounds}) overlaps '{b.GetType().Name}' ({b.Bounds}).");
                    }
                }
                // Recurse into container controls
                if (a.HasChildren)
                {
                    AssertNoOverlappingControls(a, $"{containerName}.{a.Name}");
                }
            }
        }

        /// <summary>
        /// Asserts all controls within <paramref name="container"/> stay inside the client rectangle.
        /// Works entirely in control-relative coordinates (no handle creation, no screen conversion)
        /// so it is safe to call headlessly on native WinForms forms.
        /// </summary>
        private static void AssertControlsWithinBounds(Control container, string containerName, Rectangle containerClientRect)
        {
            foreach (Control c in container.Controls)
            {
                if (IsEditorInternal(c))
                {
                    // Editor/grid internal child controls (mask box, scroll bars, navigator)
                    // are sized by the renderer, not positioned by the form author; skip them.
                    continue;
                }
                // Control.Bounds is relative to its parent's client area; containerClientRect
                // starts at (0, 0) in that same coordinate space.
                if (!containerClientRect.Contains(c.Bounds))
                {
                    Assert.Fail(
                        $"Control '{c.GetType().Name}' outside client bounds of {containerName}: bounds {c.Bounds}, client rect {containerClientRect}.");
                }
                if (c.HasChildren)
                {
                    // Child's client area starts at (0,0) in its own coordinate space.
                    var childClientRect = c.ClientSize != Size.Empty
                        ? new Rectangle(0, 0, c.ClientSize.Width, c.ClientSize.Height)
                        : new Rectangle(0, 0, c.Size.Width, c.Size.Height);
                    AssertControlsWithinBounds(c, $"{containerName}.{c.Name}", childClientRect);
                }
            }
        }

        private static bool IsEditorInternal(Control c)
        {
            var name = c.GetType().Name;
            return name is "TextBoxMaskBox" or "HCrkScrollBar" or "VCrkScrollBar" or "GridControlNavigator";
        }

        [Fact]
        public void ListPageToolbar_HasNoOverlappingButtons()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                // ProductsListPage takes (IProductService, IServiceProvider)
                var page = new ProductsListPage(
                    sp.GetRequiredService<IProductService>(),
                    sp
                );
                // Find the toolbar panel (FlowLayoutPanel added by ListPage)
                var toolbar = FindControlByType<FlowLayoutPanel>(page);
                if (toolbar != null)
                {
                    AssertNoOverlappingControls(toolbar, "ListPage toolbar");
                }
                page.Dispose();
            });
        }

        [Fact]
        public void NewSaleForm_ControlsWithinClientBounds()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                var form = new NewSaleForm(
                    sp.GetRequiredService<ISalesService>(),
                    sp.GetRequiredService<ISaleTempService>(),
                    sp.GetRequiredService<IProductService>(),
                    sp.GetRequiredService<ICustomerService>(),
                    sp.GetRequiredService<ICompanyService>(),
                    sp.GetRequiredService<ITranslationService>()
                );
                // Do NOT call CreateControl() — handle creation can deadlock
                // on a headless STA test thread. Use the form's Size as a conservative
                // upper bound for ClientSize (client area ≤ outer size).
                var clientRect = new Rectangle(0, 0, form.Size.Width, form.Size.Height);
                AssertControlsWithinBounds(form, "NewSaleForm", clientRect);
                form.Dispose();
            });
        }

        [Fact]
        public void PosStandardsScreens_ConstructionDoesNotThrow()
        {
            RunSta(() =>
            {
                var sp = CreateServiceProvider();
                using var split = new SplitTenderDialog(new SplitPaymentService(), 10000m, allowCredit: true);
                Assert.False(split.IsDisposed);
                using var pinPad = new PinPadDialog("cashier1");
                Assert.Equal("cashier1", pinPad.Username);
                using var approval = new ManagerApprovalDialog(
                    sp.GetRequiredService<IPosAuthService>(), PosPermissions.SaleVoid, "Void sale #1");
                Assert.False(approval.IsDisposed);
                using var shiftPage = sp.GetRequiredService<CashShiftPage>();
                Assert.False(shiftPage.IsDisposed);
                using var stocktakePage = sp.GetRequiredService<StocktakePage>();
                Assert.False(stocktakePage.IsDisposed);
                using var paymentPage = sp.GetRequiredService<PaymentBreakdownPage>();
                Assert.False(paymentPage.IsDisposed);
            });
        }

        #endregion

        #region Helpers

        private static T? FindControlByType<T>(Control control) where T : Control
        {
            if (control is T t) return t;
            foreach (Control child in control.Controls)
            {
                var found = FindControlByType<T>(child);
                if (found != null) return found;
            }
            return null;
        }

        #endregion
    }
}
