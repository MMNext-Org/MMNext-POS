using System.Linq;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MMNextPOS.Application;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class DependencyInjectionTests
    {
        [Fact]
        public void AddApplication_RegistersServicesRequiredByMainForm()
        {
            var services = new ServiceCollection();
            services.AddApplication(new ConfigurationBuilder().Build());

            AssertRegistration<IMainNavigationService, MainNavigationService>(services);
            AssertRegistration<IExpenseService, ExpenseService>(services);
            AssertRegistration<IExpenseTypeService, ExpenseTypeService>(services);
            AssertRegistration<IExpenseSummaryService, ExpenseSummaryService>(services);
            AssertRegistration<IRecurringExpenseService, RecurringExpenseService>(services);
            AssertRegistration<IReportMenusService, ReportMenusService>(services);
            AssertRegistration<ISalesReportService, SalesReportService>(services);
            AssertRegistration<IExpenseRepository, ExpenseRepository>(services);
            AssertRegistration<IExpenseTypeRepository, ExpenseTypeRepository>(services);
            AssertRegistration<IRecurringExpenseRepository, RecurringExpenseRepository>(services);

            // Replace database-backed dependencies with mocks so resolving the
            // newly registered services exercises DI without opening a database.
            services.AddSingleton<IRoleService>(Mock.Of<IRoleService>());
            services.AddSingleton<IMenuRoleService>(Mock.Of<IMenuRoleService>());
            services.AddSingleton<IExpenseRepository>(Mock.Of<IExpenseRepository>());
            services.AddSingleton<IExpenseTypeRepository>(Mock.Of<IExpenseTypeRepository>());
            services.AddSingleton<IRecurringExpenseRepository>(Mock.Of<IRecurringExpenseRepository>());
            services.AddSingleton<IUnitOfWork>(Mock.Of<IUnitOfWork>());
            services.AddSingleton<IReportMenusRepository>(Mock.Of<IReportMenusRepository>());
            services.AddSingleton<IAuditService>(Mock.Of<IAuditService>());

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.IsType<MainNavigationService>(scope.ServiceProvider.GetRequiredService<IMainNavigationService>());
            Assert.IsType<ExpenseService>(scope.ServiceProvider.GetRequiredService<IExpenseService>());
            Assert.IsType<ExpenseTypeService>(scope.ServiceProvider.GetRequiredService<IExpenseTypeService>());
            Assert.IsType<ExpenseSummaryService>(scope.ServiceProvider.GetRequiredService<IExpenseSummaryService>());
            Assert.IsType<RecurringExpenseService>(scope.ServiceProvider.GetRequiredService<IRecurringExpenseService>());
            Assert.IsType<ReportMenusService>(scope.ServiceProvider.GetRequiredService<IReportMenusService>());
        }

        [Fact]
        public async Task AddApplication_ReportServiceDeniesUnauthorizedReadBeforeReportRepositoryAccess()
        {
            const int roleId = 703;
            var reportRepository = new Mock<IStarProfitLossReportRepository>();
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<System.Threading.CancellationToken>()))
                .ReturnsAsync(Array.Empty<MMNextPOS.Domain.Models.MenuRole>());
            var userSession = new UserSession
            {
                CurrentUser = new MMNextPOS.Domain.Models.User { Id = 703, Username = "restricted-user" },
                Roles = new[] { new MMNextPOS.Domain.Models.Role { Id = roleId, Code = "Cashier", IsActive = true } }
            };
            var services = new ServiceCollection();
            services.AddApplication(new ConfigurationBuilder().Build());
            services.AddSingleton<IStarProfitLossReportRepository>(reportRepository.Object);
            services.AddSingleton<IMenuRoleService>(menuRoleService.Object);
            services.AddSingleton<IUserSession>(userSession);
            services.AddSingleton<IUnitOfWork>(Mock.Of<IUnitOfWork>());
            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var reportService = scope.ServiceProvider.GetRequiredService<IReportService>();

            Assert.IsType<ReportService>(reportService);
            await Assert.ThrowsAsync<System.UnauthorizedAccessException>(() => reportService.GetProfitLossReportsAsync(
                1,
                new System.DateTime(2026, 11, 1),
                new System.DateTime(2026, 11, 30)));

            reportRepository.Verify(repository => repository.GetAllAsync(It.IsAny<System.Threading.CancellationToken>()), Times.Never);
            menuRoleService.Verify(service => service.GetAllAsync(It.IsAny<System.Threading.CancellationToken>()), Times.Once);
        }

        [Fact]
        public void AddApplication_BindsClientSafeTurnstileSettingsAndRegistersBackendClient()
        {
            const string siteKey = "configured-site-key";
            const string verificationEndpoint = "https://api.example.test/security/turnstile/verify";
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Cloudflare:Turnstile:Enabled"] = "true",
                    ["Cloudflare:Turnstile:SiteKey"] = siteKey,
                    ["Cloudflare:Turnstile:VerificationEndpoint"] = verificationEndpoint
                })
                .Build();
            var services = new ServiceCollection();
            services.AddApplication(configuration);

            using var provider = services.BuildServiceProvider();
            var options = provider.GetRequiredService<IOptions<CloudflareTurnstileOptions>>().Value;
            Assert.True(options.Enabled);
            Assert.Equal(siteKey, options.SiteKey);
            Assert.Equal(verificationEndpoint, options.VerificationEndpoint);
            Assert.Null(typeof(CloudflareTurnstileOptions).GetProperty("SecretKey"));

            using var scope = provider.CreateScope();
            Assert.IsType<CloudflareTurnstileVerificationService>(
                scope.ServiceProvider.GetRequiredService<ITurnstileVerificationService>());
        }

        [Fact]
        public void AddApplication_TurnstileDefaultsToDisabledWithoutVerifierEndpoint()
        {
            var services = new ServiceCollection();
            services.AddApplication(new ConfigurationBuilder().Build());

            using var provider = services.BuildServiceProvider();
            var options = provider.GetRequiredService<IOptions<CloudflareTurnstileOptions>>().Value;

            Assert.False(options.Enabled);
            Assert.False(options.IsReady);
        }

        private static void AssertRegistration<TService, TImplementation>(IServiceCollection services)
            where TService : class
            where TImplementation : class
        {
            var registration = services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(TService));

            Assert.NotNull(registration);
            Assert.Equal(typeof(TImplementation), registration!.ImplementationType);
        }
    }
}
