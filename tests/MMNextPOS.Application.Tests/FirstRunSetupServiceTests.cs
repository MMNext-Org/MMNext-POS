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
    public class FirstRunSetupServiceTests : IDisposable
    {
        private readonly FakeCompanyRepo _companies = new();
        private readonly FakeCategoryRepo _categories = new();
        private readonly FakeUnitRepo _units = new();
        private readonly FakeTaxRepo _taxes = new();
        private readonly FakeLocationRepo _locations = new();
        private readonly FakeRoleRepo _roles = new();
        private readonly FakeUserRepo _users = new();
        private readonly FakeUserRoleRepo _userRoles = new();

        public FirstRunSetupServiceTests() => TenantContext.ResetCurrent();
        public void Dispose() => TenantContext.ResetCurrent();

        private FirstRunSetupService CreateService() => new(
            _companies, _categories, _units, _taxes, _locations,
            _roles, _users, _userRoles);

        [Fact]
        public async Task NeedsSetup_TrueWhenNoUsers_FalseAfterCreate()
        {
            var service = CreateService();
            Assert.True(await service.NeedsSetupAsync());

            await service.CreateAdminAsync("admin", "password123", "Shwe Store");

            Assert.False(await service.NeedsSetupAsync());
        }

        [Fact]
        public async Task CreateAdmin_SeedsDefaults_AndCreatesAdminUser()
        {
            var admin = await CreateService().CreateAdminAsync("owner", "password123", "Shwe Store");

            var company = Assert.Single(_companies.Items);
            Assert.Equal("Shwe Store", company.Name);
            Assert.Equal(company.Id, admin.CompanyId);

            Assert.Contains(_categories.Items, c => c.Code == "GENERAL");
            Assert.Equal(5, _units.Items.Count);
            Assert.Contains(_taxes.Items, t => t.Code == "CT5" && t.Rate == 0.05m);
            var location = Assert.Single(_locations.Items);
            Assert.True(location.IsHeadquarter);
            Assert.Equal(location.Id, admin.LocationId);
            Assert.Equal(4, _roles.Items.Count);

            Assert.Equal("owner", admin.Username);
            Assert.True(admin.IsActive);
            Assert.NotEqual("password123", admin.PasswordHash);
            Assert.True(BCrypt.Net.BCrypt.Verify("password123", admin.PasswordHash));

            var userRole = Assert.Single(_userRoles.Items);
            Assert.Equal(admin.Id, userRole.UserId);
            Assert.Equal(_roles.Items.Single(r => r.Code == "ADMIN").Id, userRole.RoleId);

            // Caller tenant context is restored after seeding.
            Assert.Equal(TenantConstants.DefaultTenantId, TenantContext.CurrentTenantIdValue);
        }

        [Fact]
        public async Task CreateAdmin_WhenUsersExist_Throws()
        {
            var service = CreateService();
            await service.CreateAdminAsync("admin", "password123");

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.CreateAdminAsync("second", "password123"));
            Assert.Single(_users.Items);
        }

        [Fact]
        public async Task CreateAdmin_InvalidInput_Throws()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.CreateAdminAsync("ab", "password123"));
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.CreateAdminAsync("admin", "short"));
            Assert.Empty(_users.Items);
        }

        [Fact]
        public async Task CreateAdmin_ReusesExistingSeeds()
        {
            // Partially seeded database (e.g. company + Admin role exist,
            // but no users): setup fills the gaps without duplicating.
            var company = await _companies.AddAsync(new Company
            {
                Code = "MAIN",
                Name = "Existing Co",
                IsActive = true
            });
            await _roles.AddAsync(new Role { Code = "ADMIN", Name = "Admin", IsActive = true });

            var admin = await CreateService().CreateAdminAsync("admin", "password123");

            Assert.Single(_companies.Items);
            Assert.Equal(company.Id, admin.CompanyId);
            Assert.Equal(4, _roles.Items.Count);
            Assert.Single(_roles.Items, r => r.Code == "ADMIN");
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
    }
}
