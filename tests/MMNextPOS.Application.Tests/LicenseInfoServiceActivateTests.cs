using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class LicenseInfoServiceActivateTests
    {
        private readonly Mock<ILicenseInfoRepository> _licenseRepoMock = new();
        private readonly Mock<IRegistrationRepository> _registrationRepoMock = new();
        private readonly Mock<IDeviceInfoRepository> _deviceRepoMock = new();
        private readonly Mock<IDeviceFingerprintService> _fingerprintMock = new();
        private readonly Mock<IUnitOfWork> _uowMock = new();
        private readonly Mock<IAuditService> _auditMock = new();

        private static readonly DeviceFingerprint SampleFingerprint = new(
            Hash: "abc123def456",
            MachineName: "POS-01",
            MacAddress: "00:11:22:33:44:55",
            CpuId: "cpu-hash",
            HardDiskSerial: "disk-hash",
            OsVersion: "Microsoft Windows 10.0.26200",
            MotherboardSerialHash: "board-hash");

        public LicenseInfoServiceActivateTests()
        {
            _fingerprintMock.Setup(f => f.GetCurrent()).Returns(SampleFingerprint);
            _registrationRepoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                                 .ReturnsAsync(new List<Registration>());
            _registrationRepoMock.Setup(r => r.AddAsync(It.IsAny<Registration>(), It.IsAny<CancellationToken>()))
                                 .ReturnsAsync((Registration r, CancellationToken _) => { r.Id = 77; return r; });
        }

        private LicenseInfoService CreateService() => new(
            _licenseRepoMock.Object,
            _registrationRepoMock.Object,
            _deviceRepoMock.Object,
            _fingerprintMock.Object,
            _uowMock.Object,
            _auditMock.Object);

        private static LicenseActivationRequest ValidRequest() => new(
            LicenseKey: "MMNEXT-ABCD-1234-5678",
            CompanyName: "Acme Co",
            ContactPerson: "Jane Doe",
            Email: "ops@acme.test",
            Phone: "+95 9 123 456 789",
            Address: "Yangon",
            MaxUsers: 5,
            MaxDevices: 2,
            SubscriptionDays: 365);

        [Fact]
        public async Task ActivateAsync_ValidRequest_PersistsLicenseAndDevice()
        {
            _licenseRepoMock.Setup(r => r.AddAsync(It.IsAny<LicenseInfo>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo l, CancellationToken _) => { l.Id = 42; return l; });
            _deviceRepoMock.Setup(r => r.GetByFingerprintAsync(SampleFingerprint.Hash, It.IsAny<CancellationToken>()))
                            .ReturnsAsync((DeviceInfo?)null);
            _deviceRepoMock.Setup(r => r.CountActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);
            _licenseRepoMock.Setup(r => r.GetByLicenseKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo?)null);

            var service = CreateService();
            var result = await service.ActivateAsync(ValidRequest());

            Assert.Equal(42, result.Id);
            Assert.Equal("MMNEXT-ABCD-1234-5678", result.LicenseKey);
            Assert.True(result.IsActivated);
            Assert.Equal(SampleFingerprint.Hash, result.ActivatedDeviceId);
            Assert.True(result.ExpiryDate > DateTime.UtcNow);

            _deviceRepoMock.Verify(r => r.AddAsync(
                It.Is<DeviceInfo>(d => d.RegistrationId == 77
                                       && d.MotherboardSerial == "board-hash"
                                       && d.HardDiskSerial == "disk-hash"
                                       && d.CpuId == "cpu-hash"),
                It.IsAny<CancellationToken>()), Times.Once);
            _registrationRepoMock.Verify(r => r.AddAsync(
                It.Is<Registration>(r => r.LicenseKey == "MMNEXT-ABCD-1234-5678" && r.CompanyName == "Acme Co"),
                It.IsAny<CancellationToken>()), Times.Once);
            _uowMock.Verify(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _uowMock.Verify(u => u.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _auditMock.Verify(a => a.LogAsync(
                nameof(LicenseInfo), 42, "Activate",
                It.IsAny<LicenseInfo?>(), It.IsAny<LicenseInfo>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ActivateAsync_DeviceAlreadyBound_UpdatesRatherThanReinsert()
        {
            var existingDevice = new DeviceInfo
            {
                Id = 7,
                DeviceFingerprint = SampleFingerprint.Hash,
                IsActive = true
            };
            _licenseRepoMock.Setup(r => r.AddAsync(It.IsAny<LicenseInfo>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo l, CancellationToken _) => { l.Id = 99; return l; });
            _licenseRepoMock.Setup(r => r.GetByLicenseKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo?)null);
            _deviceRepoMock.Setup(r => r.GetByFingerprintAsync(SampleFingerprint.Hash, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(existingDevice);
            _deviceRepoMock.Setup(r => r.CountActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

            var service = CreateService();
            var result = await service.ActivateAsync(ValidRequest());

            Assert.Equal(99, result.Id);
            _deviceRepoMock.Verify(r => r.AddAsync(It.IsAny<DeviceInfo>(), It.IsAny<CancellationToken>()), Times.Never);
            _deviceRepoMock.Verify(r => r.UpdateAsync(existingDevice, It.IsAny<CancellationToken>()), Times.Once);
            Assert.Equal(77, existingDevice.RegistrationId);
        }

        [Fact]
        public async Task ActivateAsync_DeviceLimitReached_Throws()
        {
            _licenseRepoMock.Setup(r => r.GetByLicenseKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo?)null);
            _deviceRepoMock.Setup(r => r.GetByFingerprintAsync(SampleFingerprint.Hash, It.IsAny<CancellationToken>()))
                            .ReturnsAsync((DeviceInfo?)null);
            _deviceRepoMock.Setup(r => r.CountActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(2);

            var request = ValidRequest() with { MaxDevices = 2 };
            var service = CreateService();

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.ActivateAsync(request));
        }

        [Fact]
        public async Task ActivateAsync_EmptyKey_ThrowsArgument()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.ActivateAsync(ValidRequest() with { LicenseKey = "  " }));
        }

        [Fact]
        public async Task ActivateAsync_NoCompany_ThrowsArgument()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.ActivateAsync(ValidRequest() with { CompanyName = "" }));
        }

        [Fact]
        public async Task ActivateAsync_ZeroDays_ThrowsArgument()
        {
            var service = CreateService();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.ActivateAsync(ValidRequest() with { SubscriptionDays = 0 }));
        }

        private static BusinessRegistrationRequest ValidRegistration() => new(
            BusinessName: "Shwe Myanmar Store",
            OwnerName: "Aung Aung",
            Phone: "09 123 456 789",
            Email: "shop@example.com",
            Address: "Yangon");

        [Fact]
        public async Task RegisterAsync_NoKey_GeneratesKeyWithStandardDefaults()
        {
            LicenseInfo? saved = null;
            _licenseRepoMock.Setup(r => r.AddAsync(It.IsAny<LicenseInfo>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo l, CancellationToken _) => { l.Id = 55; saved = l; return l; });
            _licenseRepoMock.Setup(r => r.GetByLicenseKeyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                            .ReturnsAsync((LicenseInfo?)null);
            _deviceRepoMock.Setup(r => r.GetByFingerprintAsync(SampleFingerprint.Hash, It.IsAny<CancellationToken>()))
                            .ReturnsAsync((DeviceInfo?)null);
            _deviceRepoMock.Setup(r => r.CountActiveAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);

            var service = CreateService();
            var result = await service.RegisterAsync(ValidRegistration());

            Assert.Equal(55, result.Id);
            Assert.StartsWith("MMNX-REG-", result.LicenseKey);
            Assert.Equal("Shwe Myanmar Store", result.CompanyName);
            Assert.Equal("Aung Aung", result.ContactPerson);
            Assert.Equal(RegistrationDefaults.MaxUsers, result.MaxUsers);
            Assert.Equal(RegistrationDefaults.MaxDevices, result.MaxDevices);
            Assert.Equal(7, RegistrationDefaults.SubscriptionDays);
            Assert.Equal(TimeSpan.FromDays(7), result.ExpiryDate - result.RegistrationDate);
            Assert.NotNull(saved);
            _deviceRepoMock.Verify(r => r.AddAsync(
                It.Is<DeviceInfo>(d => d.MotherboardSerial == "board-hash" && d.HardDiskSerial == "disk-hash"),
                It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RegisterAsync_DeviceAlreadyRegistered_CannotRestartTrial()
        {
            // Existing install (trial or paid) bound to this device:
            // re-registering must not mint a fresh free trial.
            _licenseRepoMock.Setup(r => r.GetCurrentAsync(It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new LicenseInfo
                            {
                                Id = 9,
                                LicenseKey = "MMNX-REG-EXISTING",
                                Status = "Active",
                                IsActivated = true,
                                RegistrationDate = DateTime.UtcNow.AddDays(-30),
                                ExpiryDate = DateTime.UtcNow.AddDays(335)
                            });
            _deviceRepoMock.Setup(r => r.GetByFingerprintAsync(SampleFingerprint.Hash, It.IsAny<CancellationToken>()))
                            .ReturnsAsync(new DeviceInfo
                            {
                                Id = 3,
                                DeviceFingerprint = SampleFingerprint.Hash,
                                IsActive = true
                            });

            var service = CreateService();
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(
                () => service.RegisterAsync(ValidRegistration()));

            Assert.Contains("already been registered", ex.Message);
            _licenseRepoMock.Verify(r => r.AddAsync(
                It.IsAny<LicenseInfo>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData("", "Aung Aung", "09 123 456 789", "shop@example.com")]
        [InlineData("Store", "", "09 123 456 789", "shop@example.com")]
        [InlineData("Store", "Aung Aung", "", "shop@example.com")]
        [InlineData("Store", "Aung Aung", "09 123 456 789", "not-an-email")]
        public async Task RegisterAsync_InvalidDetails_ThrowsArgument(
            string business, string owner, string phone, string email)
        {
            var service = CreateService();
            await Assert.ThrowsAsync<ArgumentException>(() =>
                service.RegisterAsync(new BusinessRegistrationRequest(business, owner, phone, email, null)));
        }

        [Theory]
        [InlineData(null, null)]
        [InlineData("", null)]
        [InlineData("To be filled by O.E.M.", null)]
        [InlineData("None", null)]
        [InlineData("00000000", null)]
        [InlineData("  wd-wcc4n1234567  ", "WD-WCC4N1234567")]
        public void NormalizeSerial_RejectsPlaceholders(string? raw, string? expected)
        {
            Assert.Equal(expected, DeviceFingerprintService.NormalizeSerial(raw));
        }
    }
}
