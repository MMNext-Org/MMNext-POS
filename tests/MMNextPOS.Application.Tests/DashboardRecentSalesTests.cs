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

namespace MMNextPOS.Application.Tests;

public sealed class DashboardRecentSalesTests
{
    [Fact]
    public async Task GetRecentSalesAsync_UsesRequestedLimitAndLocation_AndAppliesDefensiveBound()
    {
        var repository = new Mock<ISaleRepository>();
        var cancellationToken = new CancellationTokenSource().Token;
        repository.Setup(sales => sales.GetRecentAsync(2, 7, cancellationToken))
            .ReturnsAsync(new List<Sale>
            {
                new() { Id = 1 },
                new() { Id = 2 },
                new() { Id = 3 }
            });
        var service = CreateService(repository.Object);

        var result = await service.GetRecentSalesAsync(2, 7, cancellationToken);

        Assert.Equal(new[] { 1, 2 }, result.Select(sale => sale.Id));
        repository.Verify(sales => sales.GetRecentAsync(2, 7, cancellationToken), Times.Once);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task GetRecentSalesAsync_NonPositiveLimit_ReturnsEmptyWithoutRepositoryRead(int maxRecords)
    {
        var repository = new Mock<ISaleRepository>();
        var service = CreateService(repository.Object);

        var result = await service.GetRecentSalesAsync(maxRecords, locationId: 7);

        Assert.Empty(result);
        repository.Verify(
            sales => sales.GetRecentAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task GetRecentSalesAsync_ForwardsCancellationToRepository()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var repository = new Mock<ISaleRepository>();
        repository.Setup(sales => sales.GetRecentAsync(20, 7, cancellation.Token))
            .Returns(Task.FromCanceled<IReadOnlyList<Sale>>(cancellation.Token));
        var service = CreateService(repository.Object);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => service.GetRecentSalesAsync(20, 7, cancellation.Token));

        repository.Verify(sales => sales.GetRecentAsync(20, 7, cancellation.Token), Times.Once);
    }

    [Fact]
    public async Task GetRecentSalesAsync_UnauthorizedRole_DeniesAccessBeforeRepositoryRead()
    {
        var repository = new Mock<ISaleRepository>();
        var service = CreateService(repository.Object, CreateSession(7, "Cashier"));

        var failure = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetRecentSalesAsync(20, locationId: null));

        Assert.Contains("Admin or Manager", failure.Message);
        VerifyRecentSalesWasNotRead(repository);
    }

    [Theory]
    [InlineData("Admin", false, false)]
    [InlineData("Admin", true, true)]
    [InlineData("Manager", false, false)]
    [InlineData("Manager", true, true)]
    public async Task GetRecentSalesAsync_InactiveOrDeletedRole_DeniesAccessBeforeRepositoryRead(
        string roleCode,
        bool isActive,
        bool isDeleted)
    {
        var repository = new Mock<ISaleRepository>();
        var session = CreateSessionWithRole(7, roleCode, isActive, isDeleted);
        var service = CreateService(repository.Object, session);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetRecentSalesAsync(20, locationId: 7));

        VerifyRecentSalesWasNotRead(repository);
    }

    [Fact]
    public async Task GetRecentSalesAsync_UnauthenticatedUser_DeniesAccessBeforeRepositoryRead()
    {
        var repository = new Mock<ISaleRepository>();
        var service = CreateService(repository.Object, new UserSession());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetRecentSalesAsync(20, locationId: null));

        VerifyRecentSalesWasNotRead(repository);
    }

    [Fact]
    public async Task GetRecentSalesAsync_ManagerWithoutAssignedLocation_DeniesAccessBeforeRepositoryRead()
    {
        var repository = new Mock<ISaleRepository>();
        var service = CreateService(repository.Object, CreateSession(null, "Manager"));

        var failure = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetRecentSalesAsync(20, locationId: null));

        Assert.Contains("assigned location", failure.Message);
        VerifyRecentSalesWasNotRead(repository);
    }

    [Fact]
    public async Task GetRecentSalesAsync_ManagerRequestingDifferentLocation_DeniesAccessBeforeRepositoryRead()
    {
        var repository = new Mock<ISaleRepository>();
        var service = CreateService(repository.Object, CreateSession(7, "Manager"));

        var failure = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetRecentSalesAsync(20, locationId: 9));

        Assert.Contains("assigned location", failure.Message);
        VerifyRecentSalesWasNotRead(repository);
    }

    [Fact]
    public async Task GetRecentSalesAsync_ManagerWithNullRequestedLocation_UsesAssignedLocation()
    {
        var repository = new Mock<ISaleRepository>();
        repository.Setup(sales => sales.GetRecentAsync(20, 7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Sale> { new() { Id = 7, LocationId = 7 } });
        var service = CreateService(repository.Object, CreateSession(7, "Manager"));

        var result = await service.GetRecentSalesAsync(20, locationId: null);

        Assert.Equal(7, Assert.Single(result).LocationId);
        repository.Verify(sales => sales.GetRecentAsync(20, 7, It.IsAny<CancellationToken>()), Times.Once);
        VerifyRecentSalesWasNotRead(repository, expectedCalls: 1);
    }

    [Fact]
    public async Task GetRecentSalesAsync_AdminWithNullRequestedLocation_ReadsAllLocations()
    {
        var repository = new Mock<ISaleRepository>();
        repository.Setup(sales => sales.GetRecentAsync(20, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<Sale> { new() { Id = 1 } });
        var service = CreateService(repository.Object, CreateSession(null, "Admin"));

        var result = await service.GetRecentSalesAsync(20, locationId: null);

        Assert.Single(result);
        repository.Verify(sales => sales.GetRecentAsync(20, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static DashboardService CreateService(ISaleRepository saleRepository, IUserSession? userSession = null)
    {
        return new DashboardService(
            Mock.Of<IRepository<DashboardWidget>>(),
            Mock.Of<IUnitOfWork>(),
            Mock.Of<IAuditService>(),
            saleRepository,
            Mock.Of<IProductRepository>(),
            Mock.Of<IOutstandingService>(),
            userSession ?? CreateSession(null, "Admin"));
    }

    private static IUserSession CreateSession(int? locationId, params string[] roleCodes)
    {
        return new UserSession
        {
            CurrentUser = new User { LocationId = locationId },
            Roles = roleCodes.Select(code => new Role { Code = code }).ToArray()
        };
    }

    private static IUserSession CreateSessionWithRole(int? locationId, string roleCode, bool isActive, bool isDeleted)
    {
        return new UserSession
        {
            CurrentUser = new User { LocationId = locationId },
            Roles = new[] { new Role { Code = roleCode, IsActive = isActive, IsDeleted = isDeleted } }
        };
    }

    private static void VerifyRecentSalesWasNotRead(Mock<ISaleRepository> repository, int expectedCalls = 0)
    {
        repository.Verify(
            sales => sales.GetRecentAsync(It.IsAny<int>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()),
            Times.Exactly(expectedCalls));
    }
}
