using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class LicenseInfoService : ILicenseInfoService
    {
        private readonly ILicenseInfoRepository _repo;
        private readonly IRegistrationRepository _registrationRepo;
        private readonly IDeviceInfoRepository _deviceRepo;
        private readonly IDeviceFingerprintService _fingerprintService;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IAuditService _auditService;

        public LicenseInfoService(
            ILicenseInfoRepository repo,
            IRegistrationRepository registrationRepo,
            IDeviceInfoRepository deviceRepo,
            IDeviceFingerprintService fingerprintService,
            IUnitOfWork unitOfWork,
            IAuditService auditService)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _registrationRepo = registrationRepo ?? throw new ArgumentNullException(nameof(registrationRepo));
            _deviceRepo = deviceRepo ?? throw new ArgumentNullException(nameof(deviceRepo));
            _fingerprintService = fingerprintService ?? throw new ArgumentNullException(nameof(fingerprintService));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
        }

        public Task<LicenseInfo?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return _repo.GetByIdAsync(id, cancellationToken);
        }

        public async Task<LicenseInfo?> GetByLicenseKeyAsync(string licenseKey, CancellationToken cancellationToken = default)
        {
            var all = await _repo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.FirstOrDefault(l => l.LicenseKey == licenseKey);
        }

        public Task<LicenseInfo?> GetCurrentAsync(CancellationToken cancellationToken = default)
        {
            return _repo.GetCurrentAsync(cancellationToken);
        }

        public Task<IReadOnlyList<LicenseInfo>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return _repo.GetAllAsync(cancellationToken);
        }

        public async Task<LicenseInfo> AddAsync(LicenseInfo entity, CancellationToken cancellationToken = default)
        {
            var result = await _repo.AddAsync(entity, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(LicenseInfo), result.Id, "Create", null, result, 1, "System", $"Created license {result.LicenseKey}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateAsync(LicenseInfo entity, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(entity.Id, cancellationToken).ConfigureAwait(false);
            await _repo.UpdateAsync(entity, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(LicenseInfo), entity.Id, "Update", existing, entity, 1, "System", $"Updated license {entity.LicenseKey}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(LicenseInfo), id, "Delete", existing, null, 1, "System", $"Deleted license {existing?.LicenseKey ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

        public async Task<LicenseInfo> RegisterAsync(BusinessRegistrationRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.BusinessName))
                throw new ArgumentException("Business name is required.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.OwnerName))
                throw new ArgumentException("Your name is required.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.Phone))
                throw new ArgumentException("Phone number is required.", nameof(request));
            if (!IsValidEmail(request.Email))
                throw new ArgumentException("A valid email address is required.", nameof(request));

            // One keyless registration per device: if this device is
            // already bound to an existing license (trial or paid),
            // registering again must not mint a fresh free trial or
            // downgrade a paid license. A paid activation is required
            // instead. Existing licenses keep their stored expiry.
            var fingerprint = _fingerprintService.GetCurrent();
            var current = await _repo.GetCurrentAsync(cancellationToken).ConfigureAwait(false);
            var boundDevice = await _deviceRepo.GetByFingerprintAsync(fingerprint.Hash, cancellationToken).ConfigureAwait(false);
            if (current != null && boundDevice is { IsActive: true })
            {
                throw new InvalidOperationException(
                    "This device has already been registered. The free trial cannot be restarted; " +
                    "please contact MMNext to activate a paid license.");
            }

            // No key is shown to or entered by the owner: generate the
            // internal license key and apply the free-trial defaults.
            var activation = new LicenseActivationRequest(
                LicenseKey: GenerateLicenseKey(),
                CompanyName: request.BusinessName.Trim(),
                ContactPerson: request.OwnerName.Trim(),
                Email: request.Email.Trim(),
                Phone: request.Phone.Trim(),
                Address: request.Address?.Trim(),
                MaxUsers: RegistrationDefaults.MaxUsers,
                MaxDevices: RegistrationDefaults.MaxDevices,
                SubscriptionDays: RegistrationDefaults.SubscriptionDays);

            return await ActivateAsync(activation, cancellationToken).ConfigureAwait(false);
        }

        private static string GenerateLicenseKey() =>
            "MMNX-REG-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

        private static bool IsValidEmail(string? email)
        {
            if (string.IsNullOrWhiteSpace(email))
            {
                return false;
            }

            var trimmed = email.Trim();
            var at = trimmed.IndexOf('@');
            return at > 0
                   && at < trimmed.Length - 3
                   && trimmed.IndexOf('.', at) > at + 1
                   && !trimmed.Contains(' ');
        }

        public async Task<LicenseInfo> ActivateAsync(LicenseActivationRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            ValidateRequest(request);

            var fingerprint = _fingerprintService.GetCurrent();

            // Confirm there is still room on the license for this device.
            var existing = await _repo.GetByLicenseKeyAsync(request.LicenseKey, cancellationToken).ConfigureAwait(false);
            var alreadyBound = await _deviceRepo.GetByFingerprintAsync(fingerprint.Hash, cancellationToken).ConfigureAwait(false);
            var activeDeviceCount = await _deviceRepo.CountActiveAsync(cancellationToken).ConfigureAwait(false);

            if (alreadyBound == null && activeDeviceCount >= request.MaxDevices)
            {
                throw new InvalidOperationException(
                    $"This license allows {request.MaxDevices} device(s) and that limit has been reached. " +
                    "Deactivate another device before activating a new one.");
            }

            var now = DateTime.UtcNow;
            var license = new LicenseInfo
            {
                LicenseKey = request.LicenseKey.Trim(),
                CompanyName = request.CompanyName.Trim(),
                ContactPerson = request.ContactPerson?.Trim() ?? string.Empty,
                Email = request.Email?.Trim() ?? string.Empty,
                Phone = request.Phone?.Trim() ?? string.Empty,
                Address = request.Address?.Trim() ?? string.Empty,
                RegistrationDate = now,
                ExpiryDate = now.AddDays(Math.Max(1, request.SubscriptionDays)),
                MaxUsers = Math.Max(1, request.MaxUsers),
                MaxDevices = Math.Max(1, request.MaxDevices),
                Status = "Active",
                IsActivated = true,
                ActivatedDate = now,
                ActivatedDeviceId = fingerprint.Hash,
                Notes = $"Activated on {Environment.MachineName} ({fingerprint.MacAddress})"
            };

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                license = await _repo.AddAsync(license, cancellationToken).ConfigureAwait(false);

                // DeviceInfos.RegistrationId has an FK to Registrations.Id
                // (FK_DeviceInfos_Registration), NOT to LicenseInfos.Id.
                // Create (or refresh) the matching Registration row first
                // and bind the device to that id.
                var registration = await UpsertRegistrationAsync(license, now, cancellationToken).ConfigureAwait(false);

                var device = alreadyBound ?? new DeviceInfo
                {
                    RegistrationId = registration.Id,
                    DeviceFingerprint = fingerprint.Hash,
                    DeviceName = Environment.MachineName,
                    MacAddress = fingerprint.MacAddress,
                    CpuId = fingerprint.CpuId,
                    HardDiskSerial = fingerprint.HardDiskSerial,
                    MotherboardSerial = fingerprint.MotherboardSerialHash,
                    OsVersion = fingerprint.OsVersion,
                    IsActive = true,
                    LastSeenAt = now
                };

                if (alreadyBound == null)
                {
                    await _deviceRepo.AddAsync(device, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    // Re-activation on the same device: refresh fields so the
                    // new license's footprint is reflected.
                    alreadyBound.RegistrationId = registration.Id;
                    alreadyBound.IsActive = true;
                    alreadyBound.LastSeenAt = now;
                    // Backfill hardware serial hashes for devices bound by
                    // older builds that did not capture them.
                    alreadyBound.CpuId ??= fingerprint.CpuId;
                    alreadyBound.HardDiskSerial ??= fingerprint.HardDiskSerial;
                    alreadyBound.MotherboardSerial ??= fingerprint.MotherboardSerialHash;
                    await _deviceRepo.UpdateAsync(alreadyBound, cancellationToken).ConfigureAwait(false);
                }

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await _unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                throw;
            }

            await _auditService.LogAsync(
                nameof(LicenseInfo),
                license.Id,
                "Activate",
                existing,
                license,
                userId: 1,
                userName: "System",
                description: $"Activated license {license.LicenseKey} on device {fingerprint.Hash}",
                cancellationToken: cancellationToken).ConfigureAwait(false);

            return license;
        }

        private async Task<Registration> UpsertRegistrationAsync(LicenseInfo license, DateTime now, CancellationToken cancellationToken)
        {
            var all = await _registrationRepo.GetAllAsync(cancellationToken).ConfigureAwait(false);
            var existingRegistration = all.FirstOrDefault(r =>
                string.Equals(r.LicenseKey, license.LicenseKey, StringComparison.OrdinalIgnoreCase));

            if (existingRegistration == null)
            {
                var registration = new Registration
                {
                    LicenseKey = license.LicenseKey,
                    CompanyName = license.CompanyName,
                    ContactPerson = license.ContactPerson,
                    Email = license.Email,
                    Phone = license.Phone,
                    Address = license.Address,
                    RegistrationDate = now,
                    ExpiryDate = license.ExpiryDate,
                    MaxUsers = license.MaxUsers,
                    MaxDevices = license.MaxDevices,
                    Status = "Active",
                    Notes = license.Notes
                };
                return await _registrationRepo.AddAsync(registration, cancellationToken).ConfigureAwait(false);
            }

            existingRegistration.CompanyName = license.CompanyName;
            existingRegistration.ContactPerson = license.ContactPerson;
            existingRegistration.Email = license.Email;
            existingRegistration.Phone = license.Phone;
            existingRegistration.Address = license.Address;
            existingRegistration.ExpiryDate = license.ExpiryDate;
            existingRegistration.MaxUsers = license.MaxUsers;
            existingRegistration.MaxDevices = license.MaxDevices;
            existingRegistration.Status = "Active";
            existingRegistration.Notes = license.Notes;
            await _registrationRepo.UpdateAsync(existingRegistration, cancellationToken).ConfigureAwait(false);
            return existingRegistration;
        }

        private static void ValidateRequest(LicenseActivationRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.LicenseKey))
                throw new ArgumentException("License key is required.", nameof(request));
            if (request.LicenseKey.Trim().Length < 8)
                throw new ArgumentException("License key is too short.", nameof(request));
            if (string.IsNullOrWhiteSpace(request.CompanyName))
                throw new ArgumentException("Company name is required.", nameof(request));
            if (request.SubscriptionDays <= 0)
                throw new ArgumentException("Subscription days must be greater than zero.", nameof(request));
            if (request.MaxDevices <= 0)
                throw new ArgumentException("Max devices must be greater than zero.", nameof(request));
            if (request.MaxUsers <= 0)
                throw new ArgumentException("Max users must be greater than zero.", nameof(request));
        }
    }
}
