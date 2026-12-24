using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BCryptNet = BCrypt.Net.BCrypt;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>Result of a manager-approval verification at the till.</summary>
    public sealed record ManagerApprovalResult(bool Approved, User? Approver, string? Error);

    public interface IPosAuthService
    {
        /// <summary>
        /// Cashier PIN login (fast till sign-in). Returns null on bad
        /// credentials, inactive user, unset PIN or PIN lockout — the caller
        /// shows one generic message so usernames cannot be probed.
        /// </summary>
        Task<User?> AuthenticateByPinAsync(string username, string pin, CancellationToken cancellationToken = default);

        /// <summary>
        /// Verifies a manager override: the approver must be an active user
        /// in the same tenant, hold <paramref name="permission"/>, and prove
        /// identity with their password or PIN. A cashier can never approve
        /// their own void/refund/large discount this way.
        /// </summary>
        Task<ManagerApprovalResult> VerifyManagerApprovalAsync(
            string username, string secret, bool secretIsPin, string permission,
            CancellationToken cancellationToken = default);

        /// <summary>Sets (or clears, when pin is null/empty) a user's cashier PIN, BCrypt-hashed.</summary>
        Task SetPinAsync(int userId, string? pin, CancellationToken cancellationToken = default);

        /// <summary>True when any of the role codes holds the permission.</summary>
        bool RolesHavePermission(IEnumerable<string> roleCodes, string permission);
    }

    /// <summary>
    /// PIN login + manager-approval verification on top of
    /// <see cref="PosSecurityService"/> rules. PIN failures are counted per
    /// username in memory (single-till process) and lock the PIN for
    /// 5 minutes after 5 failures, per the POS-standard lockout rule.
    /// Secrets are never logged or stored in plain text.
    /// </summary>
    public sealed class PosAuthService : IPosAuthService
    {
        private readonly IUserRepository _userRepo;
        private readonly IUserRoleRepository _userRoleRepo;
        private readonly IRoleRepository _roleRepo;
        private readonly IPosSecurityService _security;

        // username (lower-cased) -> (failed attempts, last failure UTC)
        private static readonly ConcurrentDictionary<string, (int Failures, DateTime LastFailureUtc)> PinFailures = new();

        public PosAuthService(
            IUserRepository userRepo,
            IUserRoleRepository userRoleRepo,
            IRoleRepository roleRepo,
            IPosSecurityService security)
        {
            _userRepo = userRepo ?? throw new ArgumentNullException(nameof(userRepo));
            _userRoleRepo = userRoleRepo ?? throw new ArgumentNullException(nameof(userRoleRepo));
            _roleRepo = roleRepo ?? throw new ArgumentNullException(nameof(roleRepo));
            _security = security ?? throw new ArgumentNullException(nameof(security));
        }

        public bool RolesHavePermission(IEnumerable<string> roleCodes, string permission)
            => roleCodes != null && roleCodes.Any(code => _security.HasPermission(code, permission));

        public async Task<User?> AuthenticateByPinAsync(string username, string pin, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pin))
                return null;

            var key = username.Trim().ToLowerInvariant();
            if (PinFailures.TryGetValue(key, out var state)
                && _security.IsPinLockedOut(state.Failures, state.LastFailureUtc, DateTime.UtcNow))
                return null;

            // Pre-tenant lookup, same as password login (username is unique).
            var user = await _userRepo.GetByUsernameAcrossTenantsAsync(username.Trim(), cancellationToken)
                .ConfigureAwait(false);
            if (user == null || !user.IsActive || string.IsNullOrEmpty(user.PinHash)
                || !_security.VerifyPin(pin.Trim(), user.PinHash))
            {
                RecordPinFailure(key);
                return null;
            }

            PinFailures.TryRemove(key, out _);
            // Tenant context follows the authenticated user from here on.
            TenantContext.CurrentTenantIdValue = user.TenantId;
            user.LastLoginAt = DateTime.UtcNow;
            await _userRepo.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
            return user;
        }

        public async Task<ManagerApprovalResult> VerifyManagerApprovalAsync(
            string username, string secret, bool secretIsPin, string permission,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(secret))
                return new ManagerApprovalResult(false, null, "Enter the manager username and password/PIN.");

            var approver = await _userRepo.GetByUsernameAcrossTenantsAsync(username.Trim(), cancellationToken)
                .ConfigureAwait(false);
            if (approver == null || !approver.IsActive)
                return new ManagerApprovalResult(false, null, "Manager not found or inactive.");

            // Approval must come from the same shop/tenant as the till session.
            if (approver.TenantId != TenantContext.CurrentTenantIdValue)
                return new ManagerApprovalResult(false, null, "Manager belongs to a different shop.");

            var secretOk = secretIsPin
                ? _security.VerifyPin(secret.Trim(), approver.PinHash)
                : VerifyPassword(secret, approver.PasswordHash);
            if (!secretOk)
                return new ManagerApprovalResult(false, null, secretIsPin ? "Wrong manager PIN." : "Wrong manager password.");

            var roleCodes = await GetRoleCodesAsync(approver.Id, cancellationToken).ConfigureAwait(false);
            if (!RolesHavePermission(roleCodes, permission))
                return new ManagerApprovalResult(false, null,
                    $"'{approver.Username}' does not have permission for this action ({permission}).");

            return new ManagerApprovalResult(true, approver, null);
        }

        public async Task SetPinAsync(int userId, string? pin, CancellationToken cancellationToken = default)
        {
            var user = await _userRepo.GetByIdAsync(userId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException($"User {userId} not found.");
            // HashPin validates the 4-6 digit rule and throws ArgumentException.
            user.PinHash = string.IsNullOrWhiteSpace(pin) ? null : _security.HashPin(pin.Trim());
            await _userRepo.UpdateAsync(user, cancellationToken).ConfigureAwait(false);
            PinFailures.TryRemove(user.Username.Trim().ToLowerInvariant(), out _);
        }

        private async Task<IReadOnlyList<string>> GetRoleCodesAsync(int userId, CancellationToken cancellationToken)
        {
            var userRoles = await _userRoleRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var roleIds = userRoles.Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToHashSet();
            if (roleIds.Count == 0) return Array.Empty<string>();
            var roles = await _roleRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return roles.Where(r => roleIds.Contains(r.Id) && r.IsActive).Select(r => r.Code).ToList();
        }

        private static bool VerifyPassword(string password, string? passwordHash)
        {
            if (string.IsNullOrEmpty(passwordHash)) return false;
            try { return BCryptNet.Verify(password, passwordHash); }
            catch { return false; }
        }

        private static void RecordPinFailure(string key)
        {
            PinFailures.AddOrUpdate(key,
                _ => (1, DateTime.UtcNow),
                (_, old) => (old.Failures + 1, DateTime.UtcNow));
        }
    }
}
