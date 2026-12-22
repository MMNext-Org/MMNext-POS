using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Services;

namespace MMNextPOS.WinForms.Tests
{
    /// <summary>
    /// Integration tests for WinFormsReportService to verify actual report generation works correctly.
    /// These tests validate that the native template-engine report implementation functions as expected.
    /// </summary>
    /// <remarks>
    /// These tests require a real MySQL database (via Testcontainers/Docker) which is not available in this environment.
    /// They are marked as Skipped to avoid failures in CI environments without Docker.
    /// Run these tests in the Infrastructure.Tests project which has proper MySQL container support.
    /// </remarks>
    [Trait("Category", "Integration")]
    public class WinFormsReportServiceIntegrationTests
    {
        private IServiceProvider CreateWinFormsReportService()
        {
            // Set up a service provider that includes WinFormsReportService
            var services = new ServiceCollection();

            // Add mocked IUnitOfWork (required by repositories)
            var unitOfWorkMock = new Mock<IUnitOfWork>();
            unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                          .Returns(Task.CompletedTask);
            unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
                          .Returns(Task.CompletedTask);
            unitOfWorkMock.Setup(u => u.RollbackAsync(It.IsAny<CancellationToken>()))
                          .Returns(Task.CompletedTask);
            services.AddSingleton(unitOfWorkMock.Object);

            // Add mocked repositories (required by AuditService and other services)
            services.AddSingleton(Mock.Of<IChangeDateLogRepository>());

            // Add infrastructure services
            services.AddScoped<IReportMenusRepository, ReportMenusRepository>();
            services.AddScoped<IAuditService, AuditService>();
            services.AddScoped<IServiceProvider>(sp => sp);

            // Add WinFormsReportService (this is what we're testing)
            services.AddTransient<WinFormsReportService>();

            // Add application services needed by WinFormsReportService
            services.AddTransient<ISalesService, SalesService>();
            services.AddTransient<IProductService, ProductService>();
            services.AddTransient<ICustomerService, CustomerService>();
            services.AddTransient<ITranslationService, TranslationService>();
            services.AddTransient<IServiceProvider>(sp => sp);

            return services.BuildServiceProvider();
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateReportAsync_ValidReportName_ReturnsPdfBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var parameters = new Dictionary<string, object> { { "TestParam", "TestValue" } };
            var result = await service.GenerateReportAsync("DailySaleSummary", parameters);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateSaleReceiptAsync_ValidSaleId_ReturnsPdfBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var result = await service.GenerateSaleReceiptAsync(123);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateReportAsync_NonExistentReport_ReturnsBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var parameters = new Dictionary<string, object> { { "TestParam", "TestValue" } };
            var result = await service.GenerateReportAsync("NonExistentReport", parameters);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateReportAsync_NullParameters_ReturnsPdfBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var result = await service.GenerateReportAsync("DailySaleSummary", null!);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateSaleReceiptAsync_ZeroSaleId_ReturnsPdfBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var result = await service.GenerateSaleReceiptAsync(0);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        [Fact(Skip = "Requires MySQL database via Testcontainers/Docker - run in Infrastructure.Tests project")]
        public async Task GenerateDailySaleSummaryAsync_ValidDate_ReturnsCsvBytes()
        {
            // Arrange
            var serviceProvider = CreateWinFormsReportService();
            var service = serviceProvider.GetRequiredService<WinFormsReportService>();

            // Act
            var result = await service.GenerateDailySaleSummaryAsync(DateTime.UtcNow);

            // Assert
            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }
    }
}
