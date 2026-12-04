using System;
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
    public sealed class LicenseInfoServiceAuditTests
    {
        private const string TestLicenseKeySentinel = "TEST-SENTINEL-LICENSE-KEY-DO-NOT-LOG";

        private readonly Mock<ILicenseInfoRepository> _licenseRepoMock = new();
        private readonly Mock<IDeviceInfoRepository> _deviceRepoMock = new();
        private readonly Mock<IDeviceFingerprintService> _fingerprintMock = new();
        private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
        private readonly Mock<IAuditService> _auditMock = new();

        public LicenseInfoServiceAuditTests()
        {
            _auditMock
                .Setup(audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        private LicenseInfoService CreateService() => new(
            _licenseRepoMock.Object,
            _deviceRepoMock.Object,
            _fingerprintMock.Object,
            _unitOfWorkMock.Object,
            _auditMock.Object);

        [Fact]
        public async Task AddAsync_AuditDescriptionOmitsLicenseKeyAndKeepsStructuredRecord()
        {
            _licenseRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<LicenseInfo>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((LicenseInfo license, CancellationToken _) =>
                {
                    license.Id = 42;
                    return license;
                });
            var licenseToAdd = new LicenseInfo { LicenseKey = TestLicenseKeySentinel };
            var service = CreateService();

            var result = await service.AddAsync(licenseToAdd);

            _auditMock.Verify(audit => audit.LogAsync(
                nameof(LicenseInfo),
                result.Id,
                "Create",
                null,
                It.Is<object?>(newValues => newValues != null
                    && ReferenceEquals(newValues, result)
                    && newValues.GetType() == typeof(LicenseInfo)
                    && ((LicenseInfo)newValues).LicenseKey == TestLicenseKeySentinel),
                1,
                "System",
                It.Is<string?>(description => description != null
                    && description.Contains($"Created license record {result.Id}", StringComparison.Ordinal)
                    && !description.Contains(TestLicenseKeySentinel, StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_AuditDescriptionOmitsLicenseKeyAndKeepsStructuredRecords()
        {
            var existing = new LicenseInfo { Id = 42, LicenseKey = TestLicenseKeySentinel };
            var updated = new LicenseInfo { Id = 42, LicenseKey = TestLicenseKeySentinel, CompanyName = "Updated Company" };
            _licenseRepoMock
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            var service = CreateService();

            await service.UpdateAsync(updated);

            _auditMock.Verify(audit => audit.LogAsync(
                nameof(LicenseInfo),
                updated.Id,
                "Update",
                It.Is<object?>(oldValues => oldValues != null
                    && ReferenceEquals(oldValues, existing)
                    && oldValues.GetType() == typeof(LicenseInfo)
                    && ((LicenseInfo)oldValues).LicenseKey == TestLicenseKeySentinel),
                It.Is<object?>(newValues => newValues != null
                    && ReferenceEquals(newValues, updated)
                    && newValues.GetType() == typeof(LicenseInfo)
                    && ((LicenseInfo)newValues).LicenseKey == TestLicenseKeySentinel),
                1,
                "System",
                It.Is<string?>(description => description != null
                    && description.Contains($"Updated license record {updated.Id}", StringComparison.Ordinal)
                    && !description.Contains(TestLicenseKeySentinel, StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_AuditDescriptionOmitsLicenseKeyAndKeepsStructuredRecord()
        {
            var existing = new LicenseInfo { Id = 42, LicenseKey = TestLicenseKeySentinel };
            _licenseRepoMock
                .Setup(repository => repository.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            var service = CreateService();

            await service.DeleteAsync(existing.Id);

            _auditMock.Verify(audit => audit.LogAsync(
                nameof(LicenseInfo),
                existing.Id,
                "Delete",
                It.Is<object?>(oldValues => oldValues != null
                    && ReferenceEquals(oldValues, existing)
                    && oldValues.GetType() == typeof(LicenseInfo)
                    && ((LicenseInfo)oldValues).LicenseKey == TestLicenseKeySentinel),
                null,
                1,
                "System",
                It.Is<string?>(description => description != null
                    && description.Contains($"Deleted license record {existing.Id}", StringComparison.Ordinal)
                    && !description.Contains(TestLicenseKeySentinel, StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
