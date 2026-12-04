using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public sealed class DailySalesSummaryReportMenuMigrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public DailySalesSummaryReportMenuMigrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task InitializeAsync_RegistersDailySummaryMenuAndSalesRoleAccessOnce()
        {
            Assert.NotNull(_fixture.Container);

            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var initializer = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            await initializer.InitializeAsync();
            await initializer.InitializeAsync();

            const string menuSql = @"
SELECT COUNT(*)
FROM ReportMenus
WHERE Code = 'DAILY_SALE_SUMMARY' AND IsDeleted = 0";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(menuSql));

            const string permissionsSql = @"
SELECT r.Code, mr.CanView, mr.CanExport
FROM MenuRoles mr
INNER JOIN Roles r ON r.Id = mr.RoleId
WHERE mr.MenuCode = 'DAILY_SALE_SUMMARY' AND mr.IsDeleted = 0
ORDER BY r.Code";
            var permissions = (await unitOfWork.Connection.QueryAsync<RolePermission>(permissionsSql)).ToList();

            Assert.Equal(new[] { "Admin", "Cashier", "Manager" }, permissions.Select(permission => permission.Code));
            Assert.All(permissions, permission => Assert.True(permission.CanView));
            Assert.True(permissions.Single(permission => permission.Code == "Admin").CanExport);
            Assert.True(permissions.Single(permission => permission.Code == "Manager").CanExport);
            Assert.False(permissions.Single(permission => permission.Code == "Cashier").CanExport);
        }

        private sealed class RolePermission
        {
            public string Code { get; set; } = string.Empty;
            public bool CanView { get; set; }
            public bool CanExport { get; set; }
        }
    }
}
