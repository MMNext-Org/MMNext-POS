using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// First-run setup: a fresh database has no users, so nobody can log
    /// in after business registration. When the users table is empty the
    /// app shows a create-admin dialog; this service seeds the default
    /// master data (company, category, units, tax, location, roles) when
    /// missing and creates the first Admin user. Installs that already
    /// have users never see the dialog and this service refuses to run.
    /// </summary>
    public interface IFirstRunSetupService
    {
        /// <summary>True when no user exists yet (fresh install).</summary>
        Task<bool> NeedsSetupAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Seeds defaults if missing and creates the first Admin user.
        /// Throws if any user already exists.
        /// </summary>
        Task<User> CreateAdminAsync(
            string username,
            string password,
            string? businessName = null,
            CancellationToken cancellationToken = default);
    }

    public sealed class FirstRunSetupService : IFirstRunSetupService
    {
        private readonly ICompanyRepository _companies;
        private readonly ICategoryRepository _categories;
        private readonly IUnitRepository _units;
        private readonly ITaxRepository _taxes;
        private readonly ILocationRepository _locations;
        private readonly IRoleRepository _roles;
        private readonly IUserRepository _users;
        private readonly IUserRoleRepository _userRoles;

        public FirstRunSetupService(
            ICompanyRepository companies,
            ICategoryRepository categories,
            IUnitRepository units,
            ITaxRepository taxes,
            ILocationRepository locations,
            IRoleRepository roles,
            IUserRepository users,
            IUserRoleRepository userRoles)
        {
            _companies = companies ?? throw new ArgumentNullException(nameof(companies));
            _categories = categories ?? throw new ArgumentNullException(nameof(categories));
            _units = units ?? throw new ArgumentNullException(nameof(units));
            _taxes = taxes ?? throw new ArgumentNullException(nameof(taxes));
            _locations = locations ?? throw new ArgumentNullException(nameof(locations));
            _roles = roles ?? throw new ArgumentNullException(nameof(roles));
            _users = users ?? throw new ArgumentNullException(nameof(users));
            _userRoles = userRoles ?? throw new ArgumentNullException(nameof(userRoles));
        }

        public async Task<bool> NeedsSetupAsync(CancellationToken cancellationToken = default)
        {
            var users = await _users.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return users.Count == 0;
        }

        public async Task<User> CreateAdminAsync(
            string username,
            string password,
            string? businessName = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(username) || username.Trim().Length < 3)
                throw new ArgumentException("Username must be at least 3 characters.", nameof(username));
            if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
                throw new ArgumentException("Password must be at least 8 characters.", nameof(password));

            if (!await NeedsSetupAsync(cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException("Setup has already been completed; users already exist.");

            // Tenant 1 company: reuse the default-tenant company when it
            // exists, otherwise create it from the registered business
            // name. On a fresh database this is the first company row.
            var companies = await _companies.GetAllTenantsAsync(cancellationToken).ConfigureAwait(false);
            var company = companies.FirstOrDefault(c => c.Id == TenantConstants.DefaultTenantId)
                ?? companies.FirstOrDefault();
            if (company == null)
            {
                company = await _companies.AddAsync(new Company
                {
                    Code = "MAIN",
                    Name = string.IsNullOrWhiteSpace(businessName) ? "My Business" : businessName.Trim(),
                    Country = "Myanmar",
                    IsActive = true
                }, cancellationToken).ConfigureAwait(false);
            }

            var previousTenantId = TenantContext.CurrentTenantIdValue;
            try
            {
                // Seed inside the company tenant so rows are stamped with it.
                TenantContext.CurrentTenantIdValue = company.Id;

                var categories = await _categories.GetAllAsync(cancellationToken).ConfigureAwait(false);
                if (categories.All(c => !string.Equals(c.Code, "GENERAL", StringComparison.OrdinalIgnoreCase)))
                {
                    await _categories.AddAsync(new Category
                    {
                        Code = "GENERAL",
                        Name = "General",
                        DisplayOrder = 1,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false);
                }

                var units = new[]
                {
                    ("PCS", "Pieces", "pcs"),
                    ("BOX", "Box", "box"),
                    ("DOZEN", "Dozen", "dz"),
                    ("KG", "Kilogram", "kg"),
                    ("L", "Litre", "L")
                };
                var existingUnits = await _units.GetAllAsync(cancellationToken).ConfigureAwait(false);
                for (var i = 0; i < units.Length; i++)
                {
                    if (existingUnits.Any(u => string.Equals(u.Code, units[i].Item1, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    await _units.AddAsync(new Unit
                    {
                        Code = units[i].Item1,
                        Name = units[i].Item2,
                        Symbol = units[i].Item3,
                        DisplayOrder = i + 1,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false);
                }

                var taxes = new[]
                {
                    ("CT5", "Commercial Tax 5%", 0.05m, 1),
                    ("NONE", "No Tax", 0m, 2)
                };
                var existingTaxes = await _taxes.GetAllAsync(cancellationToken).ConfigureAwait(false);
                foreach (var tax in taxes)
                {
                    if (existingTaxes.Any(t => string.Equals(t.Code, tax.Item1, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    await _taxes.AddAsync(new Tax
                    {
                        Code = tax.Item1,
                        Name = tax.Item2,
                        Rate = tax.Item3,
                        DisplayOrder = tax.Item4,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false);
                }

                var locations = await _locations.GetAllAsync(cancellationToken).ConfigureAwait(false);
                var location = locations.FirstOrDefault(l =>
                        string.Equals(l.Code, "MAIN", StringComparison.OrdinalIgnoreCase))
                    ?? locations.FirstOrDefault();
                if (location == null)
                {
                    location = await _locations.AddAsync(new Location
                    {
                        Code = "MAIN",
                        Name = "Main Store",
                        IsHeadquarter = true,
                        DisplayOrder = 1,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false);
                }

                var existingRoles = (await _roles.GetAllAsync(cancellationToken).ConfigureAwait(false)).ToList();
                foreach (var roleName in new[] { "Admin", "Manager", "Cashier", "Warehouse" })
                {
                    if (existingRoles.Any(r => string.Equals(r.Code, roleName, StringComparison.OrdinalIgnoreCase)))
                        continue;
                    existingRoles.Add(await _roles.AddAsync(new Role
                    {
                        Code = roleName.ToUpperInvariant(),
                        Name = roleName,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false));
                }
                var adminRole = existingRoles.First(r =>
                    string.Equals(r.Code, "ADMIN", StringComparison.OrdinalIgnoreCase));

                var admin = await _users.AddAsync(new User
                {
                    Username = username.Trim(),
                    PasswordHash = UserService.HashPassword(password),
                    Email = string.Empty,
                    FullName = username.Trim(),
                    IsActive = true,
                    LocationId = location.Id,
                    CompanyId = company.Id
                }, cancellationToken).ConfigureAwait(false);

                await _userRoles.AddAsync(new UserRole
                {
                    UserId = admin.Id,
                    RoleId = adminRole.Id
                }, cancellationToken).ConfigureAwait(false);

                return admin;
            }
            finally
            {
                TenantContext.CurrentTenantIdValue = previousTenantId;
            }
        }
    }
}
