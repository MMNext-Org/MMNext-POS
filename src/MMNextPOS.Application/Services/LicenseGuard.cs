using System;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Evaluates the active license + device binding and returns a single
    /// pass/fail decision. The guard never throws for "expected" invalid
    /// states (no license, expired, etc.); only infrastructure failures
    /// (DB unreachable, etc.) propagate.
    /// </summary>
    public sealed class LicenseGuard : ILicenseGuard
    {
        private readonly ILicenseInfoRepository _licenseRepo;
        private readonly IDeviceInfoRepository _deviceRepo;
        private readonly IDeviceFingerprintService _fingerprintService;
        private readonly IAuditService _auditService;

        public LicenseGuard(
            ILicenseInfoRepository licenseRepo,
            IDeviceInfoRepository deviceRepo,
            IDeviceFingerprintService fingerprintService,
            IAuditService auditService)
        {
            _licenseRepo = licenseRepo ?? throw new ArgumentNullException(nameof(licenseRepo));
            _deviceRepo = deviceRepo ?? throw new ArgumentNullException(nameof(deviceRepo));
            _fingerprintService = fingerprintService ?? throw new ArgumentNullException(nameof(fingerprintService));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        public async Task<LicenseStatus> CheckAsync(CancellationToken cancellationToken = default)
        {
            var fingerprint = _fingerprintService.GetCurrent();
            var license = await _licenseRepo.GetCurrentAsync(cancellationToken).ConfigureAwait(false);

            if (license == null)
            {
                return LicenseStatus.Invalid(
                    LicenseInvalidReason.NotRegistered,
                    "No license is registered for this installation.",
                    fingerprint: fingerprint);
            }

            if (!string.Equals(license.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                var reason = license.Status?.ToLowerInvariant() switch
                {
                    "suspended" => LicenseInvalidReason.Suspended,
                    "cancelled" => LicenseInvalidReason.Cancelled,
                    _ => LicenseInvalidReason.Inactive
                };
                return LicenseStatus.Invalid(
                    reason,
                    $"License status is '{license.Status}'. Registration or renewal is required.",
                    license: license,
                    fingerprint: fingerprint);
            }

            var device = await _deviceRepo.GetByFingerprintAsync(fingerprint.Hash, cancellationToken).ConfigureAwait(false);

            // Anti-rollback: DeviceInfo.LastSeenAt is the last-run
            // timestamp, recorded on every successful check below. The
            // effective "now" never moves backwards past it, so setting
            // the system date back cannot extend a trial or revive an
            // expired license. A small tolerance absorbs normal clock
            // corrections; a larger rollback is treated as tampering.
            var now = DateTime.UtcNow;
            var lastRun = device?.LastSeenAt;
            var effectiveNow = lastRun.HasValue && lastRun.Value > now ? lastRun.Value : now;

            if (license.ExpiryDate <= effectiveNow)
            {
                if (device != null)
                {
                    await RecordLastRunAsync(device, effectiveNow, cancellationToken).ConfigureAwait(false);
                }

                var isTrial = license.ExpiryDate - license.RegistrationDate
                              <= TimeSpan.FromDays(RegistrationDefaults.SubscriptionDays + 1);
                return LicenseStatus.Invalid(
                    LicenseInvalidReason.Expired,
                    isTrial
                        ? $"Your {RegistrationDefaults.SubscriptionDays}-day free trial expired on {license.ExpiryDate:yyyy-MM-dd}. Please contact MMNext to activate a paid license to continue."
                        : $"License expired on {license.ExpiryDate:yyyy-MM-dd}. Please contact MMNext to renew or activate a paid license to continue.",
                    license: license,
                    fingerprint: fingerprint);
            }

            if (device == null || !device.IsActive)
            {
                return LicenseStatus.Invalid(
                    LicenseInvalidReason.DeviceNotBound,
                    "This device is not authorised to run the application. Please register it.",
                    license: license,
                    fingerprint: fingerprint);
            }

            if (lastRun.HasValue && now < lastRun.Value - ClockRollbackTolerance)
            {
                return LicenseStatus.Invalid(
                    LicenseInvalidReason.ClockTampered,
                    "The system date appears to have been moved backwards. Please correct the date and time on this computer, then restart MMNext POS.",
                    license: license,
                    fingerprint: fingerprint);
            }

            await RecordLastRunAsync(device, effectiveNow, cancellationToken).ConfigureAwait(false);

            return LicenseStatus.Ok(license, device, fingerprint);
        }

        // Normal NTP/manual clock corrections are seconds to minutes;
        // anything beyond this is treated as a deliberate rollback.
        private static readonly TimeSpan ClockRollbackTolerance = TimeSpan.FromHours(1);

        /// <summary>
        /// Records the last-run timestamp used by the anti-rollback
        /// check. Only ever moves forward. Best-effort: a failed write
        /// must not block a valid startup.
        /// </summary>
        private async Task RecordLastRunAsync(DeviceInfo device, DateTime effectiveNow, CancellationToken cancellationToken)
        {
            if (device.LastSeenAt.HasValue && device.LastSeenAt.Value >= effectiveNow)
            {
                return;
            }

            try
            {
                device.LastSeenAt = effectiveNow;
                await _deviceRepo.UpdateAsync(device, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // Best-effort; never let a last-run write block startup.
            }
        }
    }
}
