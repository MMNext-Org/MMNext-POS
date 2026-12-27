using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Carries the data captured by <see cref="LicenseRegistrationForm"/>
    /// to <see cref="ILicenseInfoService.ActivateAsync"/>. A single record
    /// means: register a new license, bind this device, and start the clock.
    /// </summary>
    public sealed record LicenseActivationRequest(
        string LicenseKey,
        string CompanyName,
        string? ContactPerson,
        string? Email,
        string? Phone,
        string? Address,
        int MaxUsers,
        int MaxDevices,
        int SubscriptionDays);

    /// <summary>
    /// First-run business registration captured by
    /// <see cref="LicenseRegistrationForm"/>: the owner only enters their
    /// business/owner details — no license key. The service generates the
    /// internal license key, applies the free-trial defaults below and
    /// binds this device (motherboard/disk serial hashes recorded
    /// automatically) in the same transaction.
    /// </summary>
    public sealed record BusinessRegistrationRequest(
        string BusinessName,
        string OwnerName,
        string Phone,
        string Email,
        string? Address);

    /// <summary>
    /// Free-trial defaults applied to keyless registration: a new
    /// registration runs for <see cref="SubscriptionDays"/> days, after
    /// which a paid activation is required. Licenses registered before
    /// this change keep the expiry already stored on their row.
    /// </summary>
    public static class RegistrationDefaults
    {
        public const int MaxUsers = 5;
        public const int MaxDevices = 2;
        public const int SubscriptionDays = 7;
    }

    public interface ILicenseInfoService
    {
        Task<LicenseInfo?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
        Task<LicenseInfo?> GetByLicenseKeyAsync(string licenseKey, CancellationToken cancellationToken = default);
        Task<LicenseInfo?> GetCurrentAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<LicenseInfo>> GetAllAsync(CancellationToken cancellationToken = default);
        Task<LicenseInfo> AddAsync(LicenseInfo entity, CancellationToken cancellationToken = default);
        Task UpdateAsync(LicenseInfo entity, CancellationToken cancellationToken = default);
        Task DeleteAsync(int id, CancellationToken cancellationToken = default);

        /// <summary>
        /// Validates the request, writes a new <see cref="LicenseInfo"/> row,
        /// and binds the current device in a single transaction. Returns the
        /// persisted license. Throws <see cref="ArgumentException"/> for
        /// invalid input and <see cref="InvalidOperationException"/> when the
        /// device limit would be exceeded.
        /// </summary>
        Task<LicenseInfo> ActivateAsync(LicenseActivationRequest request, CancellationToken cancellationToken = default);

        /// <summary>
        /// Keyless first-run registration: validates the business details,
        /// generates an internal license key with free-trial defaults,
        /// then activates and binds this device exactly like
        /// <see cref="ActivateAsync"/>.
        /// </summary>
        Task<LicenseInfo> RegisterAsync(BusinessRegistrationRequest request, CancellationToken cancellationToken = default);
    }
}
