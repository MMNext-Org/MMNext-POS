using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class TenantProvisioningServiceTests : IDisposable
    {
        private readonly FakeCompanyRepo _companies = new();
        private readonly FakeCategoryRepo _categories = new();
        private readonly FakeUnitRepo _units = new();
        private readonly FakeTaxRepo _taxes = new();
        private readonly FakeLocationRepo _locations = new();
        private readonly FakeRoleRepo _roles = new();
        private readonly FakeUserRepo _users = new();
        private readonly FakeUserRoleRepo _userRoles = new();
        private readonly FakeActivationCodeRepo _codes = new();

        public TenantProvisioningServiceTests() => TenantContext.ResetCurrent();
        public void Dispose() => TenantContext.ResetCurrent();

        private TenantProvisioningService CreateService() => new(
            _companies, _categories, _units, _taxes, _locations,
            _roles, _users, _userRoles, _codes);

        [Fact]
        public async Task Provision_SeedsTenantData_AndIssuesActivationCode()
        {
            var result = await CreateService().ProvisionAsync(new TenantProvisioningRequest(
                "shop01", "Shop One", "admin01", "password123", AdminEmail: "a@example.com"));

            Assert.Equal("SHOP01", result.CompanyCode);
            Assert.StartsWith("MMNX-", result.ActivationCode);

            var tenantId = result.TenantId;
            Assert.All(_categories.Items, c => Assert.Equal(tenantId, c.TenantId));
            Assert.Equal(5, _units.Items.Count);
            Assert.Contains(_units.Items, u => u.Code == "PCS");
            Assert.Contains(_taxes.Items, t => t.Code == "CT5" && t.Rate == 0.05m);
            var location = Assert.Single(_locations.Items);
            Assert.True(location.IsHeadquarter);
            Assert.Equal(4, _roles.Items.Count);

            var admin = Assert.Single(_users.Items);
            Assert.Equal(tenantId, admin.CompanyId);
            Assert.Equal(location.Id, admin.LocationId);
            Assert.NotEqual("password123", admin.PasswordHash);
            Assert.True(BCrypt.Net.BCrypt.Verify("password123", admin.PasswordHash));

            var userRole = Assert.Single(_userRoles.Items);
            Assert.Equal(admin.Id, userRole.UserId);
            Assert.Equal(_roles.Items.Single(r => r.Code == "ADMIN").Id, userRole.RoleId);

            var code = Assert.Single(_codes.Items);
            Assert.Equal("Pending", code.Status);
            Assert.Equal(tenantId, code.TenantId);
            Assert.Equal(TenantProvisioningService.HashActivationCode(result.ActivationCode), code.CodeHash);
            Assert.DoesNotContain(result.ActivationCode, code.CodeHash);

            // Caller tenant context is restored after seeding.
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
        }

        [Fact]
        public async Task Provision_DuplicateCompanyCode_Throws()
        {
            var service = CreateService();
            await service.ProvisionAsync(new TenantProvisioningRequest("SHOP01", "One", "admin1", "password123"));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.ProvisionAsync(new TenantProvisioningRequest("shop01", "Two", "admin2", "password123")));
        }

        [Fact]
        public async Task Provision_ShortPassword_Throws()
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                CreateService().ProvisionAsync(new TenantProvisioningRequest("SHOP01", "One", "admin1", "short")));
        }

        [Fact]
        public async Task Activate_ValidCode_ActivatesOnce_ThenRejectsReuse()
        {
            var service = CreateService();
            var provisioned = await service.ProvisionAsync(
                new TenantProvisioningRequest("SHOP01", "One", "admin1", "password123"));

            // Lowercase / missing separators still match (normalized hash).
            var messy = provisioned.ActivationCode.ToLowerInvariant().Replace("-", " ");
            var first = await service.ActivateAsync(messy, "device-1");
            Assert.True(first.Success);
            Assert.Equal(provisioned.TenantId, first.TenantId);
            Assert.Equal("Activated", _codes.Items.Single().Status);
            Assert.Equal("device-1", _codes.Items.Single().ActivatedDeviceId);

            var second = await service.ActivateAsync(provisioned.ActivationCode);
            Assert.False(second.Success);
        }

        [Fact]
        public async Task Activate_UnknownOrExpiredCode_Fails()
        {
            var service = CreateService();
            var unknown = await service.ActivateAsync("MMNX-AAAA-BBBB-CCCC");
            Assert.False(unknown.Success);

            var provisioned = await service.ProvisionAsync(
                new TenantProvisioningRequest("SHOP01", "One", "admin1", "password123"));
            _codes.Items.Single().ExpiresAt = DateTime.UtcNow.AddDays(-1);
            var expired = await service.ActivateAsync(provisioned.ActivationCode);
            Assert.False(expired.Success);
            Assert.Contains("expired", expired.Message);
        }

        [Fact]
        public async Task ListTenants_AndIssueActivationCode_ForExistingTenant()
        {
            var service = CreateService();
            var one = await service.ProvisionAsync(
                new TenantProvisioningRequest("SHOP01", "One", "admin1", "password123"));
            var two = await service.ProvisionAsync(
                new TenantProvisioningRequest("SHOP02", "Two", "admin2", "password123"));

            var tenants = await service.ListTenantsAsync();
            Assert.Equal(2, tenants.Count);
            Assert.Contains(tenants, t => t.Id == one.TenantId && t.Code == "SHOP01");

            var issue = await service.IssueActivationCodeAsync(two.TenantId);
            Assert.StartsWith("MMNX-", issue.ActivationCode);
            Assert.True(issue.ExpiresAt > DateTime.UtcNow.AddDays(29));
            var stored = _codes.Items.Single(
                c => c.CodeHash == TenantProvisioningService.HashActivationCode(issue.ActivationCode));
            Assert.Equal(two.TenantId, stored.TenantId);
            Assert.Equal("Pending", stored.Status);
            // Caller context restored after issuing for another tenant.
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.IssueActivationCodeAsync(99999));
        }

        private class FakeRepo<T> : IRepository<T> where T : EntityBase
        {
            private int _nextId = 100;
            public List<T> Items { get; } = new();

            public Task<T> AddAsync(T entity, CancellationToken cancellationToken = default)
            {
                entity.Id = _nextId++;
                entity.TenantId = TenantContext.CurrentTenantIdValue;
                Items.Add(entity);
                return Task.FromResult(entity);
            }

            public Task UpdateAsync(T entity, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task<T?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(i => i.Id == id));

            public Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<T>>(Items.ToList());

            public Task<PagedResult<T>> GetPageAsync(int page, int pageSize, CancellationToken cancellationToken = default)
                => Task.FromResult(new PagedResult<T> { Items = Items, TotalCount = Items.Count });
        }

        private sealed class FakeCompanyRepo : FakeRepo<Company>, ICompanyRepository
        {
            public Task<IReadOnlyList<Company>> GetAllTenantsAsync(CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<Company>>(Items.ToList());
        }
        private sealed class FakeCategoryRepo : FakeRepo<Category>, ICategoryRepository { }
        private sealed class FakeUnitRepo : FakeRepo<Unit>, IUnitRepository { }
        private sealed class FakeTaxRepo : FakeRepo<Tax>, ITaxRepository { }
        private sealed class FakeLocationRepo : FakeRepo<Location>, ILocationRepository { }
        private sealed class FakeRoleRepo : FakeRepo<Role>, IRoleRepository { }
        private sealed class FakeUserRepo : FakeRepo<User>, IUserRepository
        {
            public Task<User?> GetByUsernameAcrossTenantsAsync(string username, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(u =>
                    string.Equals(u.Username, username, StringComparison.OrdinalIgnoreCase)));
        }
        private sealed class FakeUserRoleRepo : FakeRepo<UserRole>, IUserRoleRepository { }

        private sealed class FakeActivationCodeRepo : FakeRepo<TenantActivationCode>, ITenantActivationCodeRepository
        {
            public Task<TenantActivationCode?> GetByCodeHashAsync(string codeHash, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(c => c.CodeHash == codeHash));
        }
    }
}
