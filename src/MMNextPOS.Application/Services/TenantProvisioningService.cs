using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public sealed record TenantProvisioningRequest(
        string CompanyCode,
        string CompanyName,
        string AdminUsername,
        string AdminPassword,
        string? AdminEmail = null,
        string? AdminFullName = null,
        string? Phone = null,
        string? City = null);

    public sealed record TenantProvisioningResult(
        int TenantId,
        string CompanyCode,
        int AdminUserId,
        int DefaultLocationId,
        string ActivationCode,
        DateTime ActivationCodeExpiresAt);

    public sealed record TenantActivationResult(
        bool Success,
        int? TenantId,
        string Message);

    public sealed record TenantActivationCodeIssue(
        int TenantId,
        string ActivationCode,
        DateTime ExpiresAt);

    public interface ITenantProvisioningService
    {
        Task<TenantProvisioningResult> ProvisionAsync(TenantProvisioningRequest request, CancellationToken cancellationToken = default);
        Task<TenantActivationResult> ActivateAsync(string activationCode, string? deviceId = null, CancellationToken cancellationToken = default);

        /// <summary>All tenants for the super-admin billing page (cross-tenant).</summary>
        Task<IReadOnlyList<Company>> ListTenantsAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Issue a fresh one-time activation code for an existing tenant
        /// (e.g. the original expired or was lost). Only the hash is stored;
        /// the plain code is returned once for the super admin to hand over.
        /// </summary>
        Task<TenantActivationCodeIssue> IssueActivationCodeAsync(int tenantId, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// SaaS tenant provisioning: creates the Company (tenant), seeds default
    /// master data (category, units, tax, headquarter location, roles),
    /// creates the first admin user, and issues a one-time activation code
    /// (only its SHA-256 hash is stored).
    ///
    /// Seeding runs with TenantContext switched to the new tenant so the
    /// repository layer stamps every seed row with the new TenantId; the
    /// caller's tenant context is restored afterwards. Runs as a
    /// super-admin operation: company code and admin username are globally
    /// unique (login happens before the tenant is known), enforced by the
    /// database and pre-checked here for a friendly error.
    /// </summary>
    public sealed class TenantProvisioningService : ITenantProvisioningService
    {
        public const int ActivationCodeValidDays = 30;

        // Unambiguous alphabet (no 0/O, 1/I/L) for codes read over the phone.
        private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

        private readonly ICompanyRepository _companies;
        private readonly ICategoryRepository _categories;
        private readonly IUnitRepository _units;
        private readonly ITaxRepository _taxes;
        private readonly ILocationRepository _locations;
        private readonly IRoleRepository _roles;
        private readonly IUserRepository _users;
        private readonly IUserRoleRepository _userRoles;
        private readonly ITenantActivationCodeRepository _activationCodes;

        public TenantProvisioningService(
            ICompanyRepository companies,
            ICategoryRepository categories,
            IUnitRepository units,
            ITaxRepository taxes,
            ILocationRepository locations,
            IRoleRepository roles,
            IUserRepository users,
            IUserRoleRepository userRoles,
            ITenantActivationCodeRepository activationCodes)
        {
            _companies = companies ?? throw new ArgumentNullException(nameof(companies));
            _categories = categories ?? throw new ArgumentNullException(nameof(categories));
            _units = units ?? throw new ArgumentNullException(nameof(units));
            _taxes = taxes ?? throw new ArgumentNullException(nameof(taxes));
            _locations = locations ?? throw new ArgumentNullException(nameof(locations));
            _roles = roles ?? throw new ArgumentNullException(nameof(roles));
            _users = users ?? throw new ArgumentNullException(nameof(users));
            _userRoles = userRoles ?? throw new ArgumentNullException(nameof(userRoles));
            _activationCodes = activationCodes ?? throw new ArgumentNullException(nameof(activationCodes));
        }

        public async Task<TenantProvisioningResult> ProvisionAsync(
            TenantProvisioningRequest request, CancellationToken cancellationToken = default)
        {
            EnsurePlatformTenant();
            ArgumentNullException.ThrowIfNull(request);
            var companyCode = Require(request.CompanyCode, nameof(request.CompanyCode)).ToUpperInvariant();
            var companyName = Require(request.CompanyName, nameof(request.CompanyName));
            var adminUsername = Require(request.AdminUsername, nameof(request.AdminUsername));
            if (string.IsNullOrWhiteSpace(request.AdminPassword) || request.AdminPassword.Length < 8)
                throw new ArgumentException("Admin password must be at least 8 characters.", nameof(request));

            var existingCompanies = await _companies.GetAllAsync(cancellationToken).ConfigureAwait(false);
            if (existingCompanies.Any(c => string.Equals(c.Code, companyCode, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"Company code '{companyCode}' already exists.");

            var company = await _companies.AddAsync(new Company
            {
                Code = companyCode,
                Name = companyName,
                Phone = request.Phone,
                City = request.City,
                Country = "Myanmar",
                IsActive = true
            }, cancellationToken).ConfigureAwait(false);

            var previousTenantId = TenantContext.CurrentTenantIdValue;
            try
            {
                // Seed inside the new tenant so every row is stamped with it.
                TenantContext.CurrentTenantIdValue = company.Id;

                await _categories.AddAsync(new Category
                {
                    Code = "GENERAL",
                    Name = "General",
                    DisplayOrder = 1,
                    IsActive = true
                }, cancellationToken).ConfigureAwait(false);

                var units = new[]
                {
                    ("PCS", "Pieces", "pcs"),
                    ("BOX", "Box", "box"),
                    ("DOZEN", "Dozen", "dz"),
                    ("KG", "Kilogram", "kg"),
                    ("L", "Litre", "L")
                };
                for (var i = 0; i < units.Length; i++)
                {
                    await _units.AddAsync(new Unit
                    {
                        Code = units[i].Item1,
                        Name = units[i].Item2,
                        Symbol = units[i].Item3,
                        DisplayOrder = i + 1,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false);
                }

                await _taxes.AddAsync(new Tax
                {
                    Code = "CT5",
                    Name = "Commercial Tax 5%",
                    Rate = 0.05m,
                    DisplayOrder = 1,
                    IsActive = true
                }, cancellationToken).ConfigureAwait(false);
                await _taxes.AddAsync(new Tax
                {
                    Code = "NONE",
                    Name = "No Tax",
                    Rate = 0m,
                    DisplayOrder = 2,
                    IsActive = true
                }, cancellationToken).ConfigureAwait(false);

                var location = await _locations.AddAsync(new Location
                {
                    Code = "MAIN",
                    Name = "Main Store",
                    City = request.City,
                    Phone = request.Phone,
                    IsHeadquarter = true,
                    DisplayOrder = 1,
                    IsActive = true
                }, cancellationToken).ConfigureAwait(false);

                var roleNames = new[] { "Admin", "Manager", "Cashier", "Warehouse" };
                var seededRoles = new List<Role>();
                foreach (var roleName in roleNames)
                {
                    seededRoles.Add(await _roles.AddAsync(new Role
                    {
                        Code = roleName.ToUpperInvariant(),
                        Name = roleName,
                        IsActive = true
                    }, cancellationToken).ConfigureAwait(false));
                }

                var admin = await _users.AddAsync(new User
                {
                    Username = adminUsername,
                    PasswordHash = UserService.HashPassword(request.AdminPassword),
                    Email = request.AdminEmail ?? string.Empty,
                    FullName = request.AdminFullName ?? adminUsername,
                    Phone = request.Phone,
                    IsActive = true,
                    LocationId = location.Id,
                    CompanyId = company.Id
                }, cancellationToken).ConfigureAwait(false);

                var adminRole = seededRoles.First(r => r.Code == "ADMIN");
                await _userRoles.AddAsync(new UserRole
                {
                    UserId = admin.Id,
                    RoleId = adminRole.Id
                }, cancellationToken).ConfigureAwait(false);

                var activationCode = GenerateActivationCode();
                var expiresAt = DateTime.UtcNow.AddDays(ActivationCodeValidDays);
                await _activationCodes.AddAsync(new TenantActivationCode
                {
                    CodeHash = HashActivationCode(activationCode),
                    Status = "Pending",
                    ExpiresAt = expiresAt
                }, cancellationToken).ConfigureAwait(false);

                return new TenantProvisioningResult(
                    company.Id, companyCode, admin.Id, location.Id, activationCode, expiresAt);
            }
            finally
            {
                TenantContext.CurrentTenantIdValue = previousTenantId;
            }
        }

        public Task<IReadOnlyList<Company>> ListTenantsAsync(
            CancellationToken cancellationToken = default)
        {
            EnsurePlatformTenant();
            return _companies.GetAllTenantsAsync(cancellationToken);
        }

        /// <summary>
        /// Cross-tenant operations are platform-operator only: the caller
        /// must be in the default (platform) tenant. A provisioned tenant's
        /// own Admin must never list/provision other tenants (QA C1).
        /// </summary>
        private static void EnsurePlatformTenant()
        {
            if (TenantContext.CurrentTenantIdValue != TenantConstants.DefaultTenantId)
                throw new UnauthorizedAccessException(
                    "Super-admin operations are only available to the platform tenant.");
        }

        public async Task<TenantActivationCodeIssue> IssueActivationCodeAsync(
            int tenantId, CancellationToken cancellationToken = default)
        {
            EnsurePlatformTenant();
            var tenants = await _companies.GetAllTenantsAsync(cancellationToken)
                .ConfigureAwait(false);
            if (tenants.All(t => t.Id != tenantId))
                throw new InvalidOperationException($"Tenant {tenantId} does not exist.");

            var previousTenantId = TenantContext.CurrentTenantIdValue;
            try
            {
                // Stamp the code row with the target tenant, not the caller's.
                TenantContext.CurrentTenantIdValue = tenantId;
                var activationCode = GenerateActivationCode();
                var expiresAt = DateTime.UtcNow.AddDays(ActivationCodeValidDays);
                await _activationCodes.AddAsync(new TenantActivationCode
                {
                    CodeHash = HashActivationCode(activationCode),
                    Status = "Pending",
                    ExpiresAt = expiresAt
                }, cancellationToken).ConfigureAwait(false);
                return new TenantActivationCodeIssue(tenantId, activationCode, expiresAt);
            }
            finally
            {
                TenantContext.CurrentTenantIdValue = previousTenantId;
            }
        }

        public async Task<TenantActivationResult> ActivateAsync(
            string activationCode, string? deviceId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(activationCode))
                return new TenantActivationResult(false, null, "Activation code is required.");

            var record = await _activationCodes.GetByCodeHashAsync(
                HashActivationCode(activationCode), cancellationToken).ConfigureAwait(false);
            if (record == null)
                return new TenantActivationResult(false, null, "Activation code not recognized.");
            if (record.Status == "Activated")
                return new TenantActivationResult(false, record.TenantId, "Activation code has already been used.");
            if (record.Status != "Pending")
                return new TenantActivationResult(false, record.TenantId, $"Activation code is {record.Status.ToLowerInvariant()}.");
            if (record.ExpiresAt < DateTime.UtcNow)
                return new TenantActivationResult(false, record.TenantId, "Activation code has expired.");

            var previousTenantId = TenantContext.CurrentTenantIdValue;
            try
            {
                // Update is tenant-filtered; run it inside the code's tenant.
                TenantContext.CurrentTenantIdValue = record.TenantId;
                record.Status = "Activated";
                record.ActivatedAt = DateTime.UtcNow;
                record.ActivatedDeviceId = deviceId;
                await _activationCodes.UpdateAsync(record, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                TenantContext.CurrentTenantIdValue = previousTenantId;
            }

            return new TenantActivationResult(true, record.TenantId, "Tenant activated.");
        }

        /// <summary>Generates a code like MMNX-XXXX-XXXX-XXXX.</summary>
        public static string GenerateActivationCode()
        {
            var groups = new string[3];
            for (var g = 0; g < groups.Length; g++)
            {
                var chars = new char[4];
                for (var i = 0; i < chars.Length; i++)
                    chars[i] = CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)];
                groups[g] = new string(chars);
            }
            return "MMNX-" + string.Join("-", groups);
        }

        /// <summary>Normalizes (trim, uppercase, strip separators) then SHA-256 hex.</summary>
        public static string HashActivationCode(string activationCode)
        {
            var normalized = new string(activationCode
                .Where(char.IsLetterOrDigit)
                .Select(char.ToUpperInvariant)
                .ToArray());
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string Require(string? value, string name)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new ArgumentException($"{name} is required.", name);
            return value.Trim();
        }
    }
}
