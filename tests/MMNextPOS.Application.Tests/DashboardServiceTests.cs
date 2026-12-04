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
    /// <summary>
    /// Unit tests for DashboardService.
    /// </summary>
    public class DashboardServiceTests
    {
        private readonly Mock<IRepository<DashboardWidget>> _widgetRepoMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<ISaleRepository> _saleRepositoryMock = new();
        private readonly Mock<IProductRepository> _productRepositoryMock = new();
        private readonly Mock<IOutstandingService> _outstandingServiceMock = new();
        private readonly IUserSession _userSession = new UserSession
        {
            CurrentUser = new User(),
            Roles = new[] { new Role { Code = "Admin" } }
        };

        private IDashboardService CreateService()
        {
            return new DashboardService(
                _widgetRepoMock.Object,
                _unitOfWorkMock.Object,
                _auditServiceMock.Object,
                _saleRepositoryMock.Object,
                _productRepositoryMock.Object,
                _outstandingServiceMock.Object,
                _userSession);
        }

        private void SetupHappyPath()
        {
            _widgetRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DashboardWidget { Id = 1, Name = "Test Widget", WidgetType = "KPI", IsVisible = true, IsEnabled = true });

            _widgetRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new() { Id = 1, Name = "Sales KPI", WidgetType = "KPI", IsVisible = true, DisplayOrder = 1, IsEnabled = true },
                    new() { Id = 2, Name = "Inventory Widget", WidgetType = "List", IsVisible = true, DisplayOrder = 2, IsEnabled = true },
                    new() { Id = 3, Name = "Hidden Widget", WidgetType = "Chart", IsVisible = false, DisplayOrder = 3, IsEnabled = false }
                });

            _widgetRepoMock.Setup(r => r.AddAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((DashboardWidget w, CancellationToken _) => { w.Id = 10; return w; });

            _widgetRepoMock.Setup(r => r.UpdateAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _widgetRepoMock.Setup(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _unitOfWorkMock.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task GetWidgetAsync_ExistingWidget_ReturnsWidget()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetWidgetAsync(1);

            Assert.NotNull(result);
            Assert.Equal("Test Widget", result!.Name);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_ReturnsOnlyVisibleWidgets()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetActiveWidgetsAsync();

            // Only widgets 1 and 2 are visible, widget 3 is hidden
            Assert.Equal(2, result.Count);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_TodaysSalesWidget_PopulatesValue()
        {
            const decimal expectedTotal = 123.45m;
            _widgetRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Today's Sales",
                        WidgetType = "KPI",
                        DataSource = "Sales",
                        DataSourceMethod = "GetTodayTotal",
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _saleRepositoryMock.Setup(r => r.GetTodayTotalAsync(null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(expectedTotal);

            var service = CreateService();
            var result = await service.GetActiveWidgetsAsync();

            var widget = Assert.Single(result);
            Assert.Equal(expectedTotal, widget.Value);
            _saleRepositoryMock.Verify(r => r.GetTodayTotalAsync(null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_TodaysSalesWidget_PassesRequestedLocation()
        {
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Today's Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetTodayTotal",
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _saleRepositoryMock.Setup(repository => repository.GetTodayTotalAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(123.45m);

            var result = await CreateService().GetActiveWidgetsAsync(locationId: 7);

            Assert.Equal(123.45m, Assert.Single(result).Value);
            _saleRepositoryMock.Verify(repository => repository.GetTodayTotalAsync(7, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_SalesWidgetsUseWidgetLocationWhenRequestLocationIsNull()
        {
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Branch Today's Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetTodayTotal",
                        LocationId = 7,
                        IsVisible = true,
                        IsEnabled = true
                    },
                    new()
                    {
                        Name = "Branch Recent Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetRecentSales",
                        MaxRecords = 2,
                        LocationId = 7,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _saleRepositoryMock.Setup(repository => repository.GetTodayTotalAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(321m);
            _saleRepositoryMock.Setup(repository => repository.GetRecentAsync(2, 7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<Sale> { new() { Id = 7, LocationId = 7, Status = "Completed" } });

            var result = await CreateService().GetActiveWidgetsAsync();

            var todayWidget = Assert.Single(result, widget => widget.DataSourceMethod == "GetTodayTotal");
            var recentWidget = Assert.Single(result, widget => widget.DataSourceMethod == "GetRecentSales");
            Assert.Equal(321m, todayWidget.Value);
            Assert.Equal(7, Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<Sale>>(recentWidget.Value)).LocationId);
            _saleRepositoryMock.Verify(repository => repository.GetTodayTotalAsync(7, It.IsAny<CancellationToken>()), Times.Once);
            _saleRepositoryMock.Verify(repository => repository.GetRecentAsync(2, 7, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_LowStockWidget_PopulatesProductsAndHonorsMaxRecords()
        {
            var products = new List<Product>
            {
                new() { Id = 1, Name = "Urgent item", StockQuantity = 1, MinStockAlertLevel = 3 },
                new() { Id = 2, Name = "Default-threshold item", StockQuantity = 4 },
                new() { Id = 3, Name = "Additional item", StockQuantity = 5, MinStockAlertLevel = 6 }
            };
            _widgetRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Low Stock Alert",
                        DataSource = "Inventory",
                        DataSourceMethod = "GetLowStockItems",
                        MaxRecords = 2,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _productRepositoryMock.Setup(r => r.GetLowStockProductsAsync(It.IsAny<CancellationToken>(), null, 2))
                .ReturnsAsync(products);

            var result = await CreateService().GetActiveWidgetsAsync();

            var widget = Assert.Single(result);
            var returnedProducts = Assert.IsAssignableFrom<IReadOnlyList<Product>>(widget.Value);
            Assert.Collection(returnedProducts,
                product => Assert.Equal(1, product.Id),
                product => Assert.Equal(2, product.Id));
            _productRepositoryMock.Verify(
                r => r.GetLowStockProductsAsync(It.IsAny<CancellationToken>(), null, 2),
                Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_LowStockWidgetWithZeroMaxRecords_ReturnsEmptyWithoutQuery()
        {
            _widgetRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Low Stock Alert",
                        DataSource = "Inventory",
                        DataSourceMethod = "GetLowStockItems",
                        MaxRecords = 0,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });

            var result = await CreateService().GetActiveWidgetsAsync();

            var widget = Assert.Single(result);
            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Product>>(widget.Value));
            _productRepositoryMock.Verify(
                r => r.GetLowStockProductsAsync(It.IsAny<CancellationToken>(), It.IsAny<int?>(), It.IsAny<int?>()),
                Times.Never);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_RecentSalesWidget_PopulatesSalesAndHonorsMaxRecords()
        {
            var sales = new List<Sale>
            {
                new() { Id = 3, InvoiceNo = "INV-003" },
                new() { Id = 2, InvoiceNo = "INV-002" },
                new() { Id = 1, InvoiceNo = "INV-001" }
            };
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Recent Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetRecentSales",
                        MaxRecords = 2,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _saleRepositoryMock.Setup(repository => repository.GetRecentAsync(2, null, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sales);

            var result = await CreateService().GetActiveWidgetsAsync();

            var widget = Assert.Single(result);
            var returnedSales = Assert.IsAssignableFrom<IReadOnlyList<Sale>>(widget.Value);
            Assert.Collection(returnedSales,
                sale => Assert.Equal(3, sale.Id),
                sale => Assert.Equal(2, sale.Id));
            _saleRepositoryMock.Verify(
                repository => repository.GetRecentAsync(2, null, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_OutstandingWidget_PopulatesSignedCurrentBalanceAndPassesCancellation()
        {
            using var cancellationSource = new CancellationTokenSource();
            var cancellationToken = cancellationSource.Token;
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Outstanding Balance",
                        DataSource = "Outstanding",
                        DataSourceMethod = "GetTotalOutstanding",
                        LocationId = 7,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _outstandingServiceMock.Setup(service => service.GetAllCustomerOutstandingAsync(cancellationToken))
                .ReturnsAsync(new List<CustomerOutstanding>
                {
                    new() { CustomerId = 1, Status = "Open", Balance = 125m },
                    new() { CustomerId = 2, Status = "Credit", Balance = -25m },
                    new() { CustomerId = 3, Status = "Cleared", Balance = 0m },
                    new() { CustomerId = 4, Status = "Open", Balance = 900m, IsDeleted = true }
                });

            var result = await CreateService().GetActiveWidgetsAsync(locationId: 7, cancellationToken: cancellationToken);

            var widget = Assert.Single(result);
            Assert.Equal(100m, widget.Value);
            _outstandingServiceMock.Verify(service => service.GetAllCustomerOutstandingAsync(cancellationToken), Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_OutstandingWidgetWithEmptyLedger_ReturnsZero()
        {
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Outstanding Balance",
                        DataSource = "Outstanding",
                        DataSourceMethod = "GetTotalOutstanding",
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _outstandingServiceMock.Setup(service => service.GetAllCustomerOutstandingAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<CustomerOutstanding>());

            var result = await CreateService().GetActiveWidgetsAsync();

            Assert.Equal(0m, Assert.Single(result).Value);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_RecentSalesWidget_PassesLocationAndCancellationToken()
        {
            using var cancellationSource = new CancellationTokenSource();
            var cancellationToken = cancellationSource.Token;
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Recent Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetRecentSales",
                        MaxRecords = 1,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });
            _saleRepositoryMock.Setup(repository => repository.GetRecentAsync(1, 7, cancellationToken))
                .ReturnsAsync(new List<Sale> { new() { Id = 7, LocationId = 7, Status = "Completed" } });

            var result = await CreateService().GetActiveWidgetsAsync(locationId: 7, cancellationToken: cancellationToken);

            var widget = Assert.Single(result);
            var recentSales = Assert.IsAssignableFrom<IReadOnlyList<Sale>>(widget.Value);
            Assert.Equal(7, Assert.Single(recentSales).Id);
            _saleRepositoryMock.Verify(repository => repository.GetRecentAsync(1, 7, cancellationToken), Times.Once);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_RecentSalesWidgetWithZeroMaxRecords_ReturnsEmptyWithoutQuery()
        {
            _widgetRepoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<DashboardWidget>
                {
                    new()
                    {
                        Name = "Recent Sales",
                        DataSource = "Sales",
                        DataSourceMethod = "GetRecentSales",
                        MaxRecords = 0,
                        IsVisible = true,
                        IsEnabled = true
                    }
                });

            var result = await CreateService().GetActiveWidgetsAsync();

            var widget = Assert.Single(result);
            Assert.Empty(Assert.IsAssignableFrom<IReadOnlyList<Sale>>(widget.Value));
            _saleRepositoryMock.Verify(
                repository => repository.GetRecentAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GetActiveWidgetsAsync_WithUserId_ReturnsUserSpecificOrGlobal()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetActiveWidgetsAsync(userId: 5);

            Assert.NotNull(result);
        }

        [Fact]
        public async Task CreateWidgetAsync_ValidWidget_CreatesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();
            var newWidget = new DashboardWidget
            {
                Name = "New Widget",
                WidgetType = "Chart",
                DataSource = "Sales",
                IsEnabled = true
            };

            var result = await service.CreateWidgetAsync(newWidget, userId: 1);

            Assert.NotNull(result);
            Assert.Equal(10, result.Id);
            _unitOfWorkMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWorkMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _widgetRepoMock.Verify(r => r.AddAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(DashboardWidget), 10, "Create", null, It.IsAny<object>(), 1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateWidgetAsync_ValidWidget_UpdatesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();
            var widget = new DashboardWidget
            {
                Id = 1,
                Name = "Updated Name",
                WidgetType = "Chart",
                DataSource = "Inventory",
                DisplayOrder = 5
            };

            await service.UpdateWidgetAsync(widget, userId: 1);

            _widgetRepoMock.Verify(r => r.UpdateAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(DashboardWidget), 1, "Update", It.IsAny<object>(), widget, 1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteWidgetAsync_ExistingWidget_DeletesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.DeleteWidgetAsync(1, userId: 1);

            _widgetRepoMock.Verify(r => r.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(DashboardWidget), 1, "Delete", It.IsAny<object>(), null, 1, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RefreshWidgetAsync_UpdatesTimestamp()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.RefreshWidgetAsync(1, userId: 1);

            _widgetRepoMock.Verify(r => r.UpdateAsync(It.Is<DashboardWidget>(w => w.LastRefreshedAt.HasValue && w.RefreshCount == 1), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ReorderWidgetsAsync_UpdatesDisplayOrder()
        {
            SetupHappyPath();
            var service = CreateService();
            var orders = new Dictionary<int, int> { { 1, 3 }, { 2, 1 } };

            var result = await service.ReorderWidgetsAsync(orders, userId: 1);

            Assert.NotNull(result);
            Assert.Equal(2, result.Count);
            _widgetRepoMock.Verify(r => r.UpdateAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        }

        [Theory]
        [InlineData("Create")]
        [InlineData("Update")]
        [InlineData("Delete")]
        [InlineData("Refresh")]
        [InlineData("Reorder")]
        public async Task TransactionalOperation_CancelledRequestAndRollbackFailure_PreservesOriginalFailure(string operationName)
        {
            SetupHappyPath();
            using var requestCancellation = new CancellationTokenSource();
            var originalFailure = new OperationCanceledException("The request was cancelled.", requestCancellation.Token);
            var rollbackFailure = new InvalidOperationException("Rollback failed.");
            var rollbackToken = default(CancellationToken);

            _unitOfWorkMock.Setup(unitOfWork => unitOfWork.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => requestCancellation.Cancel())
                .Returns(Task.CompletedTask);
            _unitOfWorkMock.Setup(unitOfWork => unitOfWork.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) =>
                {
                    rollbackToken = token;
                    return token.IsCancellationRequested
                        ? Task.FromException(new OperationCanceledException("Rollback received a cancelled token.", token))
                        : Task.FromException(rollbackFailure);
                });
            _widgetRepoMock.Setup(repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(originalFailure);
            _widgetRepoMock.Setup(repository => repository.AddAsync(It.IsAny<DashboardWidget>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(originalFailure);

            var service = CreateService();
            Func<Task> operation = operationName switch
            {
                "Create" => () => service.CreateWidgetAsync(new DashboardWidget { Name = "Test" }, 1, requestCancellation.Token),
                "Update" => () => service.UpdateWidgetAsync(new DashboardWidget { Id = 1 }, 1, requestCancellation.Token),
                "Delete" => () => service.DeleteWidgetAsync(1, 1, requestCancellation.Token),
                "Refresh" => () => service.RefreshWidgetAsync(1, 1, requestCancellation.Token),
                "Reorder" => () => service.ReorderWidgetsAsync(new Dictionary<int, int> { { 1, 2 } }, 1, requestCancellation.Token),
                _ => throw new ArgumentOutOfRangeException(nameof(operationName))
            };

            var actualFailure = await Assert.ThrowsAsync<OperationCanceledException>(operation);

            Assert.Same(originalFailure, actualFailure);
            Assert.Same(rollbackFailure, actualFailure.Data["RollbackFailure"]);
            Assert.True(requestCancellation.IsCancellationRequested);
            Assert.Equal(CancellationToken.None, rollbackToken);
            _unitOfWorkMock.Verify(unitOfWork => unitOfWork.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public void GetDefaultWidgets_ReturnsExpectedWidgets()
        {
            var defaults = DashboardService.GetDefaultWidgets();

            Assert.True(defaults.Count >= 3);
            Assert.Contains(defaults, w => w.Name == "Today's Sales");
            Assert.Contains(defaults, w => w.Name == "Top Products");
            Assert.Contains(defaults, w => w.Name == "Outstanding Balance"
                && w.DataSource == "Outstanding"
                && w.DataSourceMethod == "GetTotalOutstanding");
        }
    }
}
