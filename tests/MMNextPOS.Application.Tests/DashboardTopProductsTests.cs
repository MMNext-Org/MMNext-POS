using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class DashboardTopProductsTests
    {
        private readonly Mock<IRepository<DashboardWidget>> _widgetRepository = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();
        private readonly Mock<IAuditService> _auditService = new();
        private readonly Mock<ISaleRepository> _saleRepository = new();
        private readonly Mock<IProductRepository> _productRepository = new();
        private readonly Mock<IOutstandingService> _outstandingService = new();

        private DashboardService CreateService()
        {
            return new DashboardService(
                _widgetRepository.Object,
                _unitOfWork.Object,
                _auditService.Object,
                _saleRepository.Object,
                _productRepository.Object,
                _outstandingService.Object,
                new UserSession
                {
                    CurrentUser = new User(),
                    Roles = new[] { new Role { Code = "Admin" } }
                });
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_TopProductsWidgetLoadsNetQuantitiesForLastThirtyDays()
        {
            var widget = new DashboardWidget
            {
                Name = "Top Products",
                DataSource = "Sales",
                DataSourceMethod = "GetTopSellingProducts",
                TimeRange = "Last30Days",
                MaxRecords = 2,
                LocationId = 7,
                IsVisible = true,
                IsEnabled = true
            };
            _widgetRepository.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget> { widget });
            var repositoryResults = new List<TopProductSummary>
            {
                new() { ProductId = 3, ProductName = "Pencils", QuantitySold = 18 },
                new() { ProductId = 4, ProductName = "Readers", QuantitySold = 12 },
                new() { ProductId = 5, ProductName = "Blocks", QuantitySold = 9 }
            };
            DateTime? observedFrom = null;
            DateTime? observedTo = null;
            _saleRepository.Setup(repository => repository.GetTopSellingProductsAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    7,
                    2,
                    It.IsAny<CancellationToken>()))
                .Callback<DateTime, DateTime, int?, int, CancellationToken>((from, to, _, _, _) =>
                {
                    observedFrom = from;
                    observedTo = to;
                })
                .ReturnsAsync(repositoryResults);

            var beforeRequestUtc = DateTime.UtcNow;
            var result = await CreateService().GetActiveWidgetsAsync();
            var afterRequestUtc = DateTime.UtcNow;

            var loadedWidget = Assert.Single(result);
            var products = Assert.IsAssignableFrom<IReadOnlyList<TopProductSummary>>(loadedWidget.Value);
            Assert.Collection(
                products,
                product => Assert.Equal((3, "Pencils", 18L), (product.ProductId, product.ProductName, product.QuantitySold)),
                product => Assert.Equal((4, "Readers", 12L), (product.ProductId, product.ProductName, product.QuantitySold)));
            Assert.NotNull(observedFrom);
            Assert.NotNull(observedTo);
            Assert.Equal(TimeSpan.FromDays(30), observedTo!.Value - observedFrom!.Value);
            Assert.InRange(observedTo.Value, beforeRequestUtc, afterRequestUtc);
            Assert.InRange(observedFrom.Value, beforeRequestUtc.AddDays(-30), afterRequestUtc.AddDays(-30));
            _saleRepository.Verify(repository => repository.GetTopSellingProductsAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), 7, 2, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-1)]
        public async Task GetActiveWidgetsAsync_TopProductsWidgetWithNonPositiveLimitReturnsEmptyWithoutQuery(int maxRecords)
        {
            _widgetRepository.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Top Products",
                        DataSource = "Sales",
                        DataSourceMethod = "GetTopSellingProducts",
                        MaxRecords = maxRecords,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });

            var result = await CreateService().GetActiveWidgetsAsync();

            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<TopProductSummary>>(Assert.Single(result).Value));
            _saleRepository.Verify(repository => repository.GetTopSellingProductsAsync(
                It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<int?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
