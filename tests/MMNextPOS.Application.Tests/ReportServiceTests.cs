using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    /// <summary>
    /// Unit tests for ReportService: report menu management and report generation.
    /// </summary>
    public class ReportServiceTests
    {
        private readonly Mock<IReportMenusRepository> _reportMenuRepoMock = new();
        private readonly Mock<IStarCashFlowReportRepository> _cashFlowRepoMock = new();
        private readonly Mock<IStarProfitLossReportRepository> _profitLossRepoMock = new();
        private readonly Mock<IStarStockBalanceReportRepository> _stockBalanceRepoMock = new();
        private readonly Mock<IStarReorderReportRepository> _reorderRepoMock = new();
        private readonly Mock<IStarOutstandingReportRepository> _outstandingRepoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();

        private IReportService CreateService()
        {
            const int roleId = 700;
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService.Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    "CASH_FLOW", "PROFIT_LOSS", "STOCK_BALANCE", "STAR_REORDER", "OUTSTANDING"
                }.Select(code => new MenuRole { RoleId = roleId, MenuCode = code, CanView = true }).ToArray());
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 700, Username = "report-test-user" },
                Roles = new[] { new Role { Id = roleId, Code = "ReportTester", IsActive = true } }
            };

            return new ReportService(
                _reportMenuRepoMock.Object,
                _cashFlowRepoMock.Object,
                _profitLossRepoMock.Object,
                _stockBalanceRepoMock.Object,
                _reorderRepoMock.Object,
                _outstandingRepoMock.Object,
                _auditServiceMock.Object,
                menuRoleService.Object,
                userSession);
        }

        private void SetupHappyPath()
        {
            _reportMenuRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<ReportMenus>
                {
                    new() { Id = 1, Code = "RPT-001", Name = "Sales Report", IsReport = true },
                    new() { Id = 2, Code = "RPT-002", Name = "Purchase Report", IsReport = true }
                });
            _reportMenuRepoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new ReportMenus { Id = id, Code = "RPT-001", Name = "Test Report" });
            _reportMenuRepoMock.Setup(r => r.AddAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((ReportMenus rm, CancellationToken _) => { rm.Id = 1; return rm; });
            _reportMenuRepoMock.Setup(r => r.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _reportMenuRepoMock.Setup(r => r.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _reportMenuRepoMock.Setup(r => r.DeleteIfNotDeletedAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        // Report Menus
        [Fact]
        public async Task GetReportMenuByIdAsync_ExistingMenu_ReturnsMenu()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetReportMenuByIdAsync(1);

            Assert.NotNull(result);
            Assert.Equal("RPT-001", result.Code);
        }

        [Fact]
        public async Task GetReportMenusAsync_AllMenus_ReturnsAllMenus()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetReportMenusAsync();

            Assert.Equal(2, result.Count);
        }

        [Fact]
        public async Task GetReportMenusAsync_ReportsOnly_FiltersCorrectly()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Equal(2, result.Count);
        }

        [Fact]
        public async Task AddReportMenuAsync_ValidMenu_CreatesMenu()
        {
            SetupHappyPath();
            var service = CreateService();
            var menu = new ReportMenus { Code = "RPT-999", Name = "New Report", IsReport = true };

            var result = await service.AddReportMenuAsync(menu);

            Assert.Equal(1, result.Id);
            _reportMenuRepoMock.Verify(r => r.AddAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(ReportMenus), 1, "Create", null, It.IsAny<ReportMenus>(), 700, "report-test-user", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateReportMenuAsync_ExistingMenu_UpdatesMenu()
        {
            SetupHappyPath();
            var service = CreateService();
            var menu = new ReportMenus { Id = 1, Code = "RPT-001", Name = "Updated Name", IsReport = false };

            await service.UpdateReportMenuAsync(menu);

            _reportMenuRepoMock.Verify(r => r.UpdateIfNotDeletedAsync(It.Is<ReportMenus>(m => m.Name == "Updated Name"), It.IsAny<CancellationToken>()), Times.Once);
            _reportMenuRepoMock.Verify(r => r.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(ReportMenus), 1, "Update", It.IsAny<object>(), It.IsAny<ReportMenus>(), 700, "report-test-user", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateReportMenuAsync_MenuDeletedAfterLookup_DoesNotUpdateOrAudit()
        {
            _reportMenuRepoMock.Setup(repo => repo.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = 1, Code = "RPT-001", Name = "Active before concurrent delete" });
            _reportMenuRepoMock.Setup(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var service = CreateService();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateReportMenuAsync(
                new ReportMenus { Id = 1, Code = "RPT-001", Name = "Stale edit" }));

            _reportMenuRepoMock.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Once);
            _reportMenuRepoMock.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task UpdateReportMenuAsync_MissingOrDeletedMenu_DoesNotUpdateOrAudit(bool deleted)
        {
            _reportMenuRepoMock.Setup(repo => repo.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(deleted ? new ReportMenus { Id = 1, IsDeleted = true } : null);
            var service = CreateService();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateReportMenuAsync(new ReportMenus { Id = 1 }));

            _reportMenuRepoMock.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteReportMenuAsync_ExistingMenu_DeletesMenu()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.DeleteReportMenuAsync(1);

            _reportMenuRepoMock.Verify(r => r.DeleteIfNotDeletedAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _reportMenuRepoMock.Verify(r => r.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(ReportMenus), 1, "Delete", It.IsAny<object>(), null, 700, "report-test-user", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteReportMenuAsync_MissingMenu_DoesNotDeleteOrAudit()
        {
            _reportMenuRepoMock.Setup(repo => repo.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync((ReportMenus?)null);
            var service = CreateService();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteReportMenuAsync(1));

            _reportMenuRepoMock.Verify(repo => repo.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Never);
            _reportMenuRepoMock.Verify(repo => repo.DeleteIfNotDeletedAsync(1, It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteReportMenuAsync_MenuDeletedAfterLookup_DoesNotAuditSecondDelete()
        {
            _reportMenuRepoMock.Setup(repo => repo.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = 1, Code = "RPT-001", Name = "Active before concurrent delete" });
            _reportMenuRepoMock.Setup(repo => repo.DeleteIfNotDeletedAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var service = CreateService();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteReportMenuAsync(1));

            _reportMenuRepoMock.Verify(repo => repo.DeleteIfNotDeletedAsync(1, It.IsAny<CancellationToken>()), Times.Once);
            _reportMenuRepoMock.Verify(repo => repo.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        // Starman Reports - Cash Flow
        [Fact]
        public async Task GetCashFlowReportsAsync_ByLocationAndDateRange_DelegatesToRepository()
        {
            var toDate = DateTime.UtcNow;
            var fromDate = toDate.AddDays(-10);
            var report1 = new StarCashFlowReport { Id = 1, LocationId = 1, ReportDate = toDate.AddDays(-5) };
            var report2 = new StarCashFlowReport { Id = 2, LocationId = 1, ReportDate = toDate.AddDays(-2) };

            _cashFlowRepoMock.Setup(r => r.GetByLocationAndDateRangeAsync(
                    1,
                    fromDate,
                    toDate,
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarCashFlowReport> { report1, report2 });
            var service = CreateService();

            var result = await service.GetCashFlowReportsAsync(1, fromDate, toDate);

            Assert.Equal(2, result.Count);
            _cashFlowRepoMock.Verify(r => r.GetByLocationAndDateRangeAsync(
                1,
                fromDate,
                toDate,
                It.IsAny<CancellationToken>()), Times.Once);
            _cashFlowRepoMock.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        // Starman Reports - Profit/Loss
        [Fact]
        public async Task GetProfitLossReportsAsync_ByLocationAndDateRange_ReturnsFiltered()
        {
            var report1 = new StarProfitLossReport { Id = 1, LocationId = 1, FromDate = DateTime.UtcNow.AddDays(-5), ToDate = DateTime.UtcNow.AddDays(-1) };
            var report2 = new StarProfitLossReport { Id = 2, LocationId = 2, FromDate = DateTime.UtcNow.AddDays(-5), ToDate = DateTime.UtcNow.AddDays(-1) };

            _profitLossRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarProfitLossReport> { report1, report2 });
            var service = CreateService();

            var result = await service.GetProfitLossReportsAsync(1, DateTime.UtcNow.AddDays(-10), DateTime.UtcNow);

            Assert.Single(result);
        }

        [Fact]
        public async Task GetProfitLossReportsAsync_AllLocations_IncludesWholeSelectedCalendarRange()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _profitLossRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarProfitLossReport>
                {
                    new() { Id = 1, LocationId = 1, FromDate = fromDate, ToDate = toDate.AddHours(18) },
                    new() { Id = 2, LocationId = 2, FromDate = fromDate.AddDays(1), ToDate = toDate },
                    new() { Id = 3, LocationId = 1, FromDate = fromDate.AddDays(-1), ToDate = toDate },
                    new() { Id = 4, LocationId = 2, FromDate = fromDate, ToDate = toDate.AddDays(1) }
                });
            var service = CreateService();

            var result = await service.GetProfitLossReportsAsync(0, fromDate, toDate);

            Assert.Equal(new[] { 1, 2 }, result.Select(report => report.Id));
        }

        // Stock Balance
        [Fact]
        public async Task GetStockBalanceReportsAsync_ByLocation_ReturnsFiltered()
        {
            var report1 = new StarStockBalanceReport { Id = 1, LocationId = 1, ProductName = "Widget" };
            var report2 = new StarStockBalanceReport { Id = 2, LocationId = 1, ProductName = "Gadget" };

            _stockBalanceRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarStockBalanceReport> { report1, report2 });
            var service = CreateService();

            var result = await service.GetStockBalanceReportsAsync(1, DateTime.UtcNow);

            Assert.Equal(2, result.Count);
        }

        // Reorder Reports
        [Fact]
        public async Task GetReorderReportsAsync_ByLocationAndAsOfDate_ExcludesFutureSnapshots()
        {
            var asOfDate = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var report1 = new StarReorderReport
            {
                Id = 1,
                LocationId = 1,
                ProductName = "Earlier",
                CreatedAt = asOfDate.AddDays(-1)
            };
            var report2 = new StarReorderReport
            {
                Id = 2,
                LocationId = 1,
                ProductName = "Same day",
                CreatedAt = asOfDate.AddHours(23).AddMinutes(59)
            };
            var report3 = new StarReorderReport
            {
                Id = 3,
                LocationId = 1,
                ProductName = "Future",
                CreatedAt = asOfDate.AddDays(1)
            };
            var report4 = new StarReorderReport
            {
                Id = 4,
                LocationId = 2,
                ProductName = "Other location",
                CreatedAt = asOfDate.AddDays(-1)
            };
            var report5 = new StarReorderReport
            {
                Id = 5,
                LocationId = 1,
                ProductName = "Updated after date",
                CreatedAt = asOfDate.AddDays(-3),
                UpdatedAt = asOfDate.AddDays(1)
            };

            _reorderRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarReorderReport> { report1, report2, report3, report4, report5 });
            var service = CreateService();

            var result = await service.GetReorderReportsAsync(1, asOfDate);

            Assert.Equal(new[] { "Earlier", "Same day" }, result.Select(report => report.ProductName));
        }

        // Outstanding Reports
        [Fact]
        public async Task GetOutstandingReportsAsync_ByLocation_ReturnsFiltered()
        {
            var report1 = new StarOutstandingReport { Id = 1, LocationId = 1, PartyName = "Customer A" };
            var report2 = new StarOutstandingReport { Id = 2, LocationId = 2, PartyName = "Customer B" };

            _outstandingRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new List<StarOutstandingReport> { report1, report2 });
            var service = CreateService();

            var result = await service.GetOutstandingReportsAsync(2, DateTime.UtcNow);

            Assert.Single(result);
            Assert.Equal("Customer B", result[0].PartyName);
        }

        // Generic Report Generation
        [Fact]
        public async Task GenerateReportAsync_BasicGeneration_ReturnsByteArray()
        {
            SetupHappyPath();
            var service = CreateService();
            var parameters = new Dictionary<string, object> { { "TestParam", "TestValue" } };

            var result = await service.GenerateReportAsync("TestReport", parameters);

            Assert.NotNull(result);
            Assert.True(result.Length > 0);
        }

        // Sale Receipt - NotImplemented (WinForms only)
        [Fact]
        public async Task GenerateSaleReceiptAsync_ThrowsNotImplemented_InBaseLayer()
        {
            var service = CreateService();

            await Assert.ThrowsAsync<NotImplementedException>(() => service.GenerateSaleReceiptAsync(1));
        }

        // Daily Sale Summary - NotImplemented (WinForms only)
        [Fact]
        public async Task GenerateDailySaleSummaryAsync_ThrowsNotImplemented_InBaseLayer()
        {
            var service = CreateService();

            await Assert.ThrowsAsync<NotImplementedException>(() => service.GenerateDailySaleSummaryAsync(DateTime.UtcNow));
        }
    }
}
