using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using MMNextPOS.Application;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms
{
    static class Program
    {
        // Must stay a synchronous STA entry point: an async Main resumes
        // on a thread-pool (MTA) thread after its first await, so
        // Application.Run and every form would run off the STA thread and
        // OLE calls (ComboBox AutoComplete, file dialogs, clipboard)
        // throw ThreadStateException. Async startup work below is blocked
        // on with GetAwaiter().GetResult() instead; there is no
        // SynchronizationContext yet, so this cannot deadlock.
        [STAThread]
        static void Main()
        {
            // Initialise WinForms styles first so a fatal startup error can
            // always be shown in a MessageBox. A WinForms exe has no console,
            // so an unhandled exception before the first form is a silent
            // crash with no GUI and (if logging is not up yet) no log file.
            System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            System.Windows.Forms.Application.EnableVisualStyles();
            System.Windows.Forms.Application.SetCompatibleTextRenderingDefault(false);
            // Default every control to the Myanmar-capable UI font so labels
            // that never set a font still render Myanmar text.
            System.Windows.Forms.Application.SetDefaultFont(
                new System.Drawing.Font(FontHelper.UiFontFamilyName, 10F));

            try
            {
                // Load configuration from appsettings.json (env var MMNEXTPOS_CONNECTION_STRING overrides, per README)
                var configuration = LoadConfiguration();

                // Configure and initialize Serilog. Fall back to a plain file
                // sink if the configured sinks cannot be created, so logging
                // setup itself never kills startup silently.
                try
                {
                    Log.Logger = new LoggerConfiguration()
                        .ReadFrom.Configuration(configuration)
                        .CreateLogger();
                }
                catch
                {
                    Log.Logger = new LoggerConfiguration()
                        .MinimumLevel.Information()
                        .WriteTo.File("logs/log-.txt", rollingInterval: RollingInterval.Day)
                        .CreateLogger();
                }
                var healthCheckCts = new CancellationTokenSource();
                Task? healthCheckTask = null;
                SyncBackgroundLoop? syncLoop = null;

                try
                {
                    // Configure DI container
                    var services = new ServiceCollection();

                    // Register Serilog logger
                    services.AddSingleton<Serilog.ILogger>(sp => Log.Logger);
                    services.AddSingleton<Microsoft.Extensions.Logging.ILogger>(sp =>
                        new Microsoft.Extensions.Logging.LoggerFactory().CreateLogger("MMNextPOS"));

                    // Route ILogger<T> through Serilog (required by Infrastructure services
                    // like MigrationRunner that take typed loggers via constructor injection).
                    services.AddLogging(builder => builder.AddSerilog(Log.Logger, dispose: false));

                    services.AddApplication(configuration); // registers repos & services

                    // Core Forms
                    services.AddTransient<LoginForm>();
                    services.AddTransient<MainForm>();
                    services.AddTransient<NewSaleForm>();
                    services.AddTransient<LiveSaleForm>();
                    services.AddTransient<OutstandingForm>();
                    services.AddTransient<ReportsViewerForm>(); // Reports viewer
                    services.AddTransient<AssistantChatPage>(); // Burmese AI assistant chat
                    services.AddTransient<ThemePickerPage>(); // Theme picker (5 palettes)
                    services.AddTransient<DeviceSettingsPage>(); // Scanner + thermal printer devices
                    // POS standards screens: cash shift X/Z, stocktake, payment breakdown
                    services.AddTransient<CashShiftPage>();
                    services.AddTransient<StocktakePage>();
                    services.AddTransient<PaymentBreakdownPage>();
                    // Real ESC/POS transport (spooler RAW) overrides the
                    // Application dry-run file transport registered earlier.
                    services.AddScoped<IRawPrinterTransport, Services.WindowsRawPrinterTransport>();
                    services.AddTransient<ChangePasswordForm>();
                    services.AddTransient<ResetPasswordForm>();
                    services.AddTransient<LicenseRegistrationForm>(); // License activation
                    services.AddTransient<FirstRunAdminForm>(); // First-run admin setup

                    // WinForms Services
                    services.AddTransient<IReportService, Services.WinFormsReportService>(); // WinForms native template-engine ReportService

                    // Core ListPages
                    services.AddTransient<ProductsListPage>();
                    services.AddTransient<CustomersListPage>();
                    services.AddTransient<SalesListPage>();
                    services.AddTransient<OutstandingListPage>();

                    // Master Data ListPages
                    services.AddTransient<CategoriesListPage>();
                    services.AddTransient<UnitsListPage>();
                    services.AddTransient<GroupsListPage>();
                    services.AddTransient<CurrenciesListPage>();
                    services.AddTransient<TaxesListPage>();
                    services.AddTransient<DiscountsListPage>();
                    services.AddTransient<LocationsListPage>();
                    services.AddTransient<CompaniesListPage>();
                    services.AddTransient<UsersListPage>();
                    services.AddTransient<RolesListPage>();
                    services.AddTransient<ReportMenusListPage>();
                    services.AddTransient<EmailSettingsListPage>();
                    services.AddTransient<SuppliersListPage>();

                    // Theme & Language ListPages
                    services.AddTransient<ThemesListPage>();
                    services.AddTransient<LanguagesListPage>();

                    // System administration screens
                    services.AddTransient<BackupsListPage>();
                    services.AddTransient<MigrationsListPage>();
                    services.AddTransient<SuperAdminForm>();
                    services.AddTransient<ConnectionTestPage>();

                    // Transaction ListPages
                    services.AddTransient<SaleTempsListPage>();
                    services.AddTransient<SalesReturnsListPage>();
                    services.AddTransient<PurchasesListPage>();
                    services.AddTransient<PurchaseReturnsListPage>();
                    services.AddTransient<StockMovementsListPage>();
                    services.AddTransient<AssembliesListPage>();
                    services.AddTransient<StockTransfersListPage>();
                    services.AddTransient<ExpensesListPage>();
                    services.AddTransient<ExpenseTypesListPage>();
                    services.AddTransient<JournalVouchersListPage>();
                    services.AddTransient<PaymentsListPage>();

                    // Edit forms resolved via IServiceProvider from list pages
                    services.AddTransient<CategoryEditForm>(); services.AddTransient<CompanyEditForm>();
                    services.AddTransient<ProductEditForm>();
                    services.AddTransient<StockEntryForm>();
                    services.AddTransient<StockIssueForm>();
                    services.AddTransient<StockAdjustmentForm>();
                    services.AddTransient<SalesHoldForm>();
                    services.AddTransient<CurrencyEditForm>();
                    services.AddTransient<CustomerEditForm>();
                    services.AddTransient<DiscountEditForm>();
                    services.AddTransient<EmailSettingEditForm>();
                    services.AddTransient<ExpenseEditForm>();
                    services.AddTransient<ExpenseTypeEditForm>();
                    services.AddTransient<JournalVoucherEditForm>();
                    services.AddTransient<GroupEditForm>();
                    services.AddTransient<LanguageEditForm>();
                    services.AddTransient<LocationEditForm>();
                    services.AddTransient<PaymentEditForm>();
                    services.AddTransient<PurchaseEditForm>();
                    services.AddTransient<PurchaseReturnEditForm>();
                    services.AddTransient<ReportMenuEditForm>();
                    services.AddTransient<RoleEditForm>();
                    services.AddTransient<SalesReturnEditForm>();
                    services.AddTransient<SaleTempEditForm>();
                    services.AddTransient<SupplierEditForm>();
                    services.AddTransient<TaxEditForm>();
                    services.AddTransient<ThemeEditForm>();
                    services.AddTransient<UnitEditForm>();
                    services.AddTransient<UserEditForm>();

                    // Import dialogs
                    services.AddTransient<CustomerImportDialog>();
                    services.AddTransient<SupplierImportDialog>();

                    // Dashboards
                    services.AddTransient<QuickSummaryDashboardPage>();
                    services.AddTransient<DataViewDashboardPage>();
                    services.AddTransient<FinancialViewDashboardPage>();
                    services.AddTransient<DashboardWidgetsListPage>();
                    services.AddTransient<DashboardWidgetEditForm>();

                    // Printers
                    services.AddTransient<PrinterSettingsListPage>();
                    services.AddTransient<PrinterSettingEditForm>();

                    // Inventory & menu registers
                    services.AddTransient<SerialNumbersListPage>();
                    services.AddTransient<SalePriceHistoryListPage>();
                    services.AddTransient<MenuRolesListPage>();
                    services.AddTransient<MenuRoleEditForm>();

                    // Starman multi-site
                    services.AddTransient<RemoteWarehousesListPage>();
                    services.AddTransient<RemoteWarehouseEditForm>();
                    services.AddTransient<StarStockTransfersReceivedListPage>();
                    services.AddTransient<StarStockTransferReceivedEditForm>();
                    services.AddTransient<StarSalePriceTransfersListPage>();
                    services.AddTransient<StarSalePriceTransferEditForm>();

                    // Register configuration so forms can read appsettings values (e.g. Turnstile site key).
                    services.AddSingleton<IConfiguration>(configuration);

                    // Build provider
                    // ValidateOnBuild: fail fast at startup if any registration
                    // cannot be constructed (missing dependency), instead of
                    // crashing later when a form/service is first resolved
                    // (e.g. IRepository<DashboardWidget> after login).
                    // ValidateScopes stays off: scoped services are resolved
                    // from the root provider in this WinForms host.
                    using var serviceProvider = services.BuildServiceProvider(
                        new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = false });

                    // Start the health check endpoint in background (after DI is built)
                    healthCheckTask = Task.Run(() => RunHealthCheckEndpoint(configuration, serviceProvider, healthCheckCts.Token));

                    // Wire the singleton translation service into the UI localization layer
                    // so every AsyncFormBase-derived form localizes automatically.
                    FormLocalizer.Initialize(serviceProvider.GetRequiredService<ITranslationService>());
                    // Myanmar by default; a persisted toggle choice wins.
                    // Applied before the login form so the whole app,
                    // login included, starts in the chosen language.
                    FormLocalizer.LoadPersistedLanguage();

                    // Wire the active theme into the native ThemeApplier so
                    // ThemeService.ApplyThemeAsync actually changes the shell appearance.
                    serviceProvider.GetRequiredService<IThemeService>().ThemeApplied += ThemeApplier.Apply;

                    // Ensure DB schema exists before launching UI
                    var dbInit = serviceProvider.GetRequiredService<DatabaseInitializer>();
                    dbInit.InitializeAsync().GetAwaiter().GetResult();

                    // Seeding the StarReorder report-menu entry is
                    // non-critical: never let it block startup.
                    try
                    {
                        ReportMenuInitializer.InitializeAsync(serviceProvider).GetAwaiter().GetResult();
                    }
                    catch (Exception ex)
                    {
                        Log.Warning(ex, "Report menu seed failed; continuing startup");
                    }

                    // Background cloud-sync loop: drains the offline outbox
                    // when a Sync endpoint is configured, idles otherwise.
                    // Each tick resolves the scoped worker in a fresh scope.
                    var syncOptions = serviceProvider
                        .GetRequiredService<Microsoft.Extensions.Options.IOptions<SyncOptions>>().Value;
                    syncLoop = new SyncBackgroundLoop(
                        async ct =>
                        {
                            using var scope = serviceProvider.CreateScope();
                            var worker = scope.ServiceProvider
                                .GetRequiredService<ISyncWorkerService>();
                            return await worker.RunOnceAsync(ct);
                        },
                        TimeSpan.FromSeconds(Math.Max(5, syncOptions.PollIntervalSeconds)),
                        ex => Log.Warning(ex, "Sync loop tick failed; will retry next interval"));
                    syncLoop.Start();
                    Log.Information(syncOptions.IsConfigured
                        ? "Cloud sync loop started (endpoint configured)."
                        : "Cloud sync loop idle (no Sync endpoint configured); outbox queues locally.");

                    // Restore the user's theme choice before the login form
                    // so the whole app (login included) starts themed.
                    ThemeManager.LoadPersisted();

                    // License gate: enforce activation + device binding before login.
                    if (!EnforceLicense(serviceProvider))
                    {
                        return;
                    }

                    // First-run gate: a fresh database has no users, so
                    // nobody could log in. Create the admin account (and
                    // seed defaults) before the login form. Installs with
                    // existing users skip this entirely.
                    if (!EnforceFirstRunSetup(serviceProvider))
                    {
                        return;
                    }

                    // Login loop - continue until user exits (not logout)
                    DialogResult loginResult;
                    MainForm? mainForm = null;
                    do
                    {
                        // Show LoginForm
                        var loginForm = serviceProvider.GetRequiredService<LoginForm>();
                        loginResult = loginForm.ShowDialog();
                        loginForm.Dispose();

                        if (loginResult != DialogResult.OK)
                        {
                            // User cancelled or login failed - exit application
                            return;
                        }

                        // Resolve the main form (UserSession is already populated)
                        mainForm = serviceProvider.GetRequiredService<MainForm>();

                        System.Windows.Forms.Application.Run(mainForm);

                        // Check if user logged out (DialogResult.Abort)
                        // If so, the loop will continue and show LoginForm again
                    }
                    while (mainForm?.DialogResult == DialogResult.Abort);
                }
                finally
                {
                    if (syncLoop != null)
                    {
                        try { syncLoop.StopAsync().Wait(TimeSpan.FromSeconds(5)); }
                        catch { /* shutdown best-effort */ }
                    }
                    healthCheckCts.Cancel();
                    // Wait() rethrows TaskCanceledException when the listener task is cancelled
                    // mid-flight - that is the normal shutdown path, so swallow it explicitly.
                    try
                    {
                        healthCheckTask?.Wait(TimeSpan.FromSeconds(5));
                    }
                    catch (AggregateException ex) when (ex.InnerException is TaskCanceledException or OperationCanceledException)
                    {
                        // expected on shutdown
                    }
                    catch (OperationCanceledException)
                    {
                        // expected on shutdown
                    }
                    // Do NOT CloseAndFlush here: this finally runs before
                    // the outer catch logs the fatal error, and closing
                    // the logger first silently drops that log entry
                    // (the stack trace we need to diagnose startup
                    // failures). The outer finally flushes instead.
                }
            }
            catch (Exception ex)
            {
                // Never rethrow: a WinForms exe has no console, so the user
                // would see the app vanish with no error and no GUI.
                try { Log.Fatal(ex, "Application terminated unexpectedly"); }
                catch { /* logging must not mask the real error */ }
                ShowFatalStartupError(ex);
            }
            finally
            {
                Log.CloseAndFlush();
            }
        }

        /// <summary>
        /// Shows a fatal startup error with setup guidance. The most common
        /// first-run cause is the database: MySQL not running, the
        /// <c>mmnextpos</c> database not created yet, or the placeholder
        /// connection string in appsettings.json (root, empty password)
        /// not matching the local MySQL install.
        /// </summary>
        static void ShowFatalStartupError(Exception ex)
        {
            var message =
                "MMNext POS could not start.\n\n" +
                ex.GetType().Name + ": " + ex.Message + "\n\n" +
                "Details (also in the log file):\n" +
                Truncate(ex.ToString(), 1500) + "\n\n" +
                "Please check:\n" +
                "1. MySQL server is installed and running (localhost:3306).\n" +
                "2. The connection string in appsettings.json " +
                "(ConnectionStrings:Default) matches your MySQL user/password, " +
                "or set the MMNEXTPOS_CONNECTION_STRING environment variable.\n" +
                "   Example: Server=localhost;Database=mmnextpos;User ID=root;Password=YOUR_PASSWORD;\n" +
                "3. See logs\\log-*.txt next to the application for details.";

            try
            {
                MessageBox.Show(
                    message,
                    FormLocalizer.Translate("MMNext POS — Startup Error"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            catch
            {
                // Last resort: nothing else we can surface to the user.
            }
        }

        static string Truncate(string value, int maxLength) =>
            value.Length <= maxLength ? value : value[..maxLength] + "\n... (truncated)";

        /// <summary>
        /// Verifies the active license + device binding. When invalid, shows
        /// the registration form so the user can activate. Returns false if
        /// the user cancels — the caller should exit the application.
        /// </summary>
        static bool EnforceLicense(IServiceProvider rootProvider)
        {
            const int maxAttempts = 3;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                LicenseStatus status;
                using (var scope = rootProvider.CreateScope())
                {
                    var guard = scope.ServiceProvider.GetRequiredService<ILicenseGuard>();
                    status = guard.CheckAsync().GetAwaiter().GetResult();
                }

                if (status.IsValid)
                {
                    return true;
                }

                Log.Warning("License check failed: {Reason} - {Message}", status.Reason, status.Message);

                using var regScope = rootProvider.CreateScope();
                var form = regScope.ServiceProvider.GetRequiredService<LicenseRegistrationForm>();
                form.Prepopulate(status);
                var result = form.ShowDialog();

                if (result != DialogResult.OK)
                {
                    MessageBox.Show(
                        FormLocalizer.TranslateMessage(status.Message),
                        FormLocalizer.Translate("MMNext POS — License Required"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return false;
                }
            }

            MessageBox.Show(
                FormLocalizer.TranslateMessage("License activation did not succeed after multiple attempts. The application will now exit."),
                FormLocalizer.Translate("MMNext POS — License Required"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
            return false;
        }

        /// <summary>
        /// Shows the create-admin dialog when setup is not completed:
        /// no users yet, or only the migration-seeded default admin
        /// (fresh install, right after business registration).
        /// Returns false if the user cancels — the caller should exit.
        /// </summary>
        static bool EnforceFirstRunSetup(IServiceProvider rootProvider)
        {
            bool needsSetup;
            using (var scope = rootProvider.CreateScope())
            {
                var setup = scope.ServiceProvider.GetRequiredService<IFirstRunSetupService>();
                needsSetup = setup.NeedsSetupAsync().GetAwaiter().GetResult();
            }

            if (!needsSetup)
            {
                return true;
            }

            Log.Information("First-run setup not completed; showing create-admin dialog.");
            using var formScope = rootProvider.CreateScope();
            var form = formScope.ServiceProvider.GetRequiredService<FirstRunAdminForm>();
            var result = form.ShowDialog();

            if (result != DialogResult.OK)
            {
                MessageBox.Show(
                    FormLocalizer.TranslateMessage("An admin account is required before you can log in. The application will now exit; run it again to finish setup."),
                    FormLocalizer.Translate("MMNext POS — Setup Required"),
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }

            return true;
        }

        static async Task RunHealthCheckEndpoint(IConfiguration configuration, IServiceProvider rootProvider, CancellationToken cancellationToken)
        {
            var healthCheckPort = configuration.GetValue<int>("HealthChecks:Port", 5001);
            var healthCheckPath = configuration.GetValue<string>("HealthChecks:Path", "/health");

            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = "MMNextPOS Health Checks",
                ContentRootPath = Directory.GetCurrentDirectory()
            });

            builder.WebHost.UseUrls($"http://localhost:{healthCheckPort}");
            builder.WebHost.ConfigureKestrel(options =>
            {
                options.ListenLocalhost(healthCheckPort);
            });

            builder.Services.AddHealthChecks()
                .AddAsyncCheck("Database", async (CancellationToken ct) =>
                {
                    try
                    {
                        using var scope = CreateHealthCheckScope(rootProvider);
                        var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
                        await dbInit.InitializeAsync(ct);
                        return HealthCheckResult.Healthy("Database connection OK");
                    }
                    catch (Exception ex)
                    {
                        return HealthCheckResult.Unhealthy("Database connection failed", ex);
                    }
                })
                .AddCheck("Disk Space", () =>
                {
                    var drives = System.IO.DriveInfo.GetDrives();
                    var systemDrive = drives.FirstOrDefault(d => d.IsReady && d.Name.StartsWith("C"));
                    if (systemDrive != null)
                    {
                        var freeSpaceGB = systemDrive.AvailableFreeSpace / (1024 * 1024 * 1024);
                        if (freeSpaceGB < 1)
                            return HealthCheckResult.Degraded($"Low disk space: {freeSpaceGB:F1} GB free");
                        if (freeSpaceGB < 5)
                            return HealthCheckResult.Degraded($"Low disk space: {freeSpaceGB:F1} GB free");
                    }
                    return HealthCheckResult.Healthy("Disk space OK");
                })
                .AddCheck("Memory", () =>
                {
                    var process = System.Diagnostics.Process.GetCurrentProcess();
                    var workingSetMB = process.WorkingSet64 / (1024 * 1024);
                    if (workingSetMB > 1000)
                        return HealthCheckResult.Degraded($"High memory usage: {workingSetMB} MB");
                    return HealthCheckResult.Healthy($"Memory usage: {workingSetMB} MB");
                });

            var app = builder.Build();

            app.MapHealthChecks("/health", new HealthCheckOptions
            {
                Predicate = _ => true,
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    var result = new
                    {
                        status = report.Status.ToString(),
                        checks = report.Entries.Select(e => new
                        {
                            name = e.Key,
                            status = e.Value.Status.ToString(),
                            description = e.Value.Description,
                            duration = e.Value.Duration.TotalMilliseconds
                        }),
                        totalDuration = report.TotalDuration.TotalMilliseconds
                    };
                    await context.Response.WriteAsJsonAsync(result);
                }
            });

            app.MapHealthChecks("/health/live", new HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains("live"),
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new { status = report.Status.ToString() });
                }
            });

            app.MapHealthChecks("/health/ready", new HealthCheckOptions
            {
                Predicate = check => check.Tags.Contains("ready"),
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "application/json";
                    await context.Response.WriteAsJsonAsync(new { status = report.Status.ToString() });
                }
            });

            // Add a simple UI for health checks
            app.MapHealthChecks("/health-ui", new HealthCheckOptions
            {
                Predicate = _ => true,
                ResponseWriter = async (context, report) =>
                {
                    context.Response.ContentType = "text/html";
                    var html = $@"
<!DOCTYPE html>
<html>
<head>
    <title>MMNextPOS Health Checks</title>
    <style>
        body {{ font-family: Arial, sans-serif; margin: 20px; }}
        .healthy {{ color: green; }}
        .degraded {{ color: orange; }}
        .unhealthy {{ color: red; }}
        table {{ border-collapse: collapse; width: 100%; }}
        th, td {{ border: 1px solid #ddd; padding: 8px; text-align: left; }}
        th {{ background-color: #f2f2f2; }}
    </style>
</head>
<body>
    <h1>MMNextPOS Health Checks</h1>
    <p>Status: <span class='{report.Status.ToString().ToLower()}'>{report.Status}</span></p>
    <p>Total Duration: {report.TotalDuration.TotalMilliseconds:F0} ms</p>
    <table>
        <tr><th>Check</th><th>Status</th><th>Description</th><th>Duration (ms)</th></tr>
";
                    foreach (var entry in report.Entries)
                    {
                        html += $"<tr><td>{entry.Key}</td><td class='{entry.Value.Status.ToString().ToLower()}'>{entry.Value.Status}</td><td>{entry.Value.Description}</td><td>{entry.Value.Duration.TotalMilliseconds:F0}</td></tr>";
                    }
                    html += @"
    </table>
</body>
</html>";
                    await context.Response.WriteAsync(html);
                }
            });

            Log.Information("Starting health check endpoint on http://localhost:{Port}{Path}", healthCheckPort, healthCheckPath);
            await app.RunAsync(cancellationToken);
        }

        static IServiceScope CreateHealthCheckScope(IServiceProvider rootProvider)
        {
            return rootProvider.CreateScope();
        }

        /// <summary>
        /// Loads appsettings.json and applies the MMNEXTPOS_CONNECTION_STRING
        /// environment variable override documented in the README. This keeps
        /// real credentials out of the tracked appsettings.json file.
        /// </summary>
        static IConfiguration LoadConfiguration()
        {
            // appsettings.json is copied next to the exe, but `dotnet run`
            // from the repo root leaves the working directory at the root,
            // where there is no appsettings.json. Search the working
            // directory first (allows a local override), then the exe
            // folder, instead of crashing before logging even starts.
            var basePath = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"))
                ? Directory.GetCurrentDirectory()
                : AppContext.BaseDirectory;

            var configuration = new ConfigurationBuilder()
                .SetBasePath(basePath)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .Build();

            var envConnectionString = Environment.GetEnvironmentVariable("MMNEXTPOS_CONNECTION_STRING");
            if (!string.IsNullOrWhiteSpace(envConnectionString))
            {
                configuration["ConnectionStrings:Default"] = envConnectionString;
            }

            return configuration;
        }
    }
}
