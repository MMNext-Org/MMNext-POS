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
    public class StarCashFlowReportServiceTests
    {
        private static ReportService CreateService(IStarCashFlowReportRepository cashFlowRepository)
        {
            const int roleId = 701;
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new MenuRole { RoleId = roleId, MenuCode = "CASH_FLOW", CanView = true } });

            return new ReportService(
                Mock.Of<IReportMenusRepository>(),
                cashFlowRepository,
                Mock.Of<IStarProfitLossReportRepository>(),
                Mock.Of<IStarStockBalanceReportRepository>(),
                Mock.Of<IStarReorderReportRepository>(),
                Mock.Of<IStarOutstandingReportRepository>(),
                Mock.Of<IAuditService>(),
                menuRoleService.Object,
                new UserSession
                {
                    CurrentUser = new User { Id = roleId, Username = "cashflow-test-user" },
                    Roles = new[] { new Role { Id = roleId, Code = "CashFlowTester", IsActive = true } }
                });
        }

        [Fact]
        public async Task GetCashFlowReportsAsync_ForwardsExactLocationAndDateBoundsAndReturnsRepositoryRows()
        {
            const int locationId = 7;
            var fromDate = new DateTime(2026, 11, 1, 8, 0, 0);
            var toDate = new DateTime(2026, 11, 30, 18, 0, 0);
            IReadOnlyList<StarCashFlowReport> repositoryRows = new List<StarCashFlowReport>
            {
                new() { Id = 1, LocationId = locationId, ReportDate = fromDate },
                new() { Id = 2, LocationId = locationId, ReportDate = toDate }
            };
            var repository = new Mock<IStarCashFlowReportRepository>();
            repository.Setup(r => r.GetByLocationAndDateRangeAsync(
                    locationId,
                    fromDate,
                    toDate,
                    CancellationToken.None))
                .ReturnsAsync(repositoryRows);
            var service = CreateService(repository.Object);

            var result = await service.GetCashFlowReportsAsync(locationId, fromDate, toDate);

            Assert.Same(repositoryRows, result);
            repository.Verify(r => r.GetByLocationAndDateRangeAsync(
                locationId,
                fromDate,
                toDate,
                CancellationToken.None), Times.Once);
            repository.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetCashFlowReportsAsync_ForwardsCancellationAndDoesNotTreatZeroLocationAsAllLocations()
        {
            const int locationId = 0;
            var fromDate = new DateTime(2026, 11, 1, 8, 0, 0);
            var toDate = new DateTime(2026, 11, 30, 18, 0, 0);
            using var cancellationSource = new CancellationTokenSource();
            var repository = new Mock<IStarCashFlowReportRepository>();
            repository.Setup(r => r.GetByLocationAndDateRangeAsync(
                    locationId,
                    fromDate,
                    toDate,
                    cancellationSource.Token))
                .ReturnsAsync(Array.Empty<StarCashFlowReport>());
            var service = CreateService(repository.Object);

            var result = await service.GetCashFlowReportsAsync(
                locationId,
                fromDate,
                toDate,
                cancellationSource.Token);

            Assert.Empty(result);
            repository.Verify(r => r.GetByLocationAndDateRangeAsync(
                locationId,
                fromDate,
                toDate,
                cancellationSource.Token), Times.Once);
            repository.Verify(r => r.GetAllAsync(It.IsAny<CancellationToken>()), Times.Never);
        }
    }
}
