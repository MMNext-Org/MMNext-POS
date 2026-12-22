using System;
using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class DependencyInjectionTests
    {
        [Fact]
        public void AddApplication_ResolvesPreviouslyUnregisteredServices()
        {
            // Regression: IReportMenusService (and 18 other services/repos)
            // had implementations and consumers but no DI registration,
            // crashing the app at startup with "No service for type ...".
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = "Server=localhost;Database=mmnextpos;User ID=root;Password=test"
                })
                .Build();
            var services = new ServiceCollection();
            services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
            services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
            services.AddSingleton<IConfiguration>(configuration);
            services.AddApplication(configuration);

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();
            var sp = scope.ServiceProvider;

            Assert.NotNull(sp.GetRequiredService<IReportMenusService>());
            Assert.NotNull(sp.GetRequiredService<IMainNavigationService>());
            Assert.NotNull(sp.GetRequiredService<IExpenseService>());
            Assert.NotNull(sp.GetRequiredService<IExpenseTypeService>());
            Assert.NotNull(sp.GetRequiredService<IExpenseSummaryService>());
            Assert.NotNull(sp.GetRequiredService<IAppInfoService>());
            Assert.NotNull(sp.GetRequiredService<IDeviceRequestService>());
            Assert.NotNull(sp.GetRequiredService<IMobileClientService>());
            Assert.NotNull(sp.GetRequiredService<IPcClientService>());
            Assert.NotNull(sp.GetRequiredService<IPCUpdateService>());
            Assert.NotNull(sp.GetRequiredService<IIssueHeaderService>());
            Assert.NotNull(sp.GetRequiredService<IPurchaseReportService>());
            Assert.NotNull(sp.GetRequiredService<ISalesReportService>());
            Assert.NotNull(sp.GetRequiredService<IDeviceInfoRepository>());
            Assert.NotNull(sp.GetRequiredService<IExpenseRepository>());
            Assert.NotNull(sp.GetRequiredService<IExpenseTypeRepository>());
            Assert.NotNull(sp.GetRequiredService<ILinkedStockRepository>());
            Assert.NotNull(sp.GetRequiredService<IRegistrationRepository>());
            Assert.NotNull(sp.GetRequiredService<ISalePriceHistoryRepository>());
        }
    }
}
