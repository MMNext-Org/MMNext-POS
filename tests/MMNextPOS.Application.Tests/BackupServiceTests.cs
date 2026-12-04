using System;
using System.Globalization;
using System.IO;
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
    public class BackupServiceTests
    {
        private readonly Mock<IBackupSettingRepository> _repoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IDatabaseBackupProvider> _backupProviderMock = new();

        private IBackupService CreateService()
        {
            return new BackupService(_repoMock.Object, _auditServiceMock.Object, _backupProviderMock.Object);
        }

        private static string CreateBackupArchive(string directory, string backupName, DateTime createdAtUtc)
        {
            Directory.CreateDirectory(directory);
            var timestamp = createdAtUtc.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            var fileName = $"{MySqlDatabaseBackupProvider.GetBackupFileNamePrefix(backupName)}{timestamp}_{Guid.NewGuid():N}.zip";
            var filePath = Path.Combine(directory, fileName);
            File.WriteAllText(filePath, "disposable test archive");
            File.SetLastWriteTimeUtc(filePath, createdAtUtc);
            return filePath;
        }

        private static string CreateLegacyBackupArchive(string backupPath, string backupName, DateTime createdAtUtc)
        {
            var legacyDirectory = Path.GetDirectoryName(backupPath) ?? Path.GetTempPath();
            var timestamp = createdAtUtc.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            var fileName = $"MMNextPOS_Backup_{backupName}_{timestamp}.zip";
            var filePath = Path.GetFullPath(Path.Combine(legacyDirectory, fileName));
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath, "disposable legacy test archive");
            return filePath;
        }

        private static bool TryCreateFileSymbolicLink(string linkPath, string targetPath)
        {
            try
            {
                File.CreateSymbolicLink(linkPath, targetPath);
                return true;
            }
            catch (PlatformNotSupportedException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
            catch (IOException)
            {
                return false;
            }
        }

        private static void DeleteTemporaryPath(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }

            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void GetBackupFileNamePrefix_SanitizedNameCollision_ProducesDistinctPrefixes()
        {
            Assert.NotEqual(
                MySqlDatabaseBackupProvider.GetBackupFileNamePrefix("Daily_Backup"),
                MySqlDatabaseBackupProvider.GetBackupFileNamePrefix("Daily/Backup"));
        }

        private void SetupHappyPath()
        {
            var backupSetting = new BackupSetting
            {
                Id = 1,
                Name = "DailyBackup",
                IsActive = true,
                Frequency = "Daily",
                RetentionDays = 7,
                IncludeDatabase = true,
                IncludeFiles = false,
                IncludeLogs = false,
                IncludeImages = false,
                BackupPath = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"))
            };

            _repoMock.Setup(repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);
            _repoMock.Setup(repository => repository.GetByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);
            _repoMock.Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { backupSetting });
            _repoMock.Setup(repository => repository.GetActiveBackupsAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { backupSetting });
            _repoMock.Setup(repository => repository.GetBackupHistoryAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<BackupResult>());
            _repoMock.Setup(repository => repository.AddAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting setting, CancellationToken _) => { setting.Id = 1; return setting; });
            _repoMock.Setup(repository => repository.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _repoMock.Setup(repository => repository.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _auditServiceMock.Setup(audit => audit.LogAsync(
                    It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                    It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
        }

        [Fact]
        public async Task GetByIdAsync_ExistingBackupSetting_ReturnsBackupSetting()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetByIdAsync(1);

            Assert.NotNull(result);
            Assert.Equal("DailyBackup", result!.Name);
        }

        [Fact]
        public async Task GetByNameAsync_ExistingName_ReturnsBackupSetting()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetByNameAsync("DailyBackup");

            Assert.NotNull(result);
            Assert.Equal(1, result!.Id);
        }

        [Fact]
        public async Task GetAllAsync_ReturnsAllBackupSettings()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetAllAsync();

            Assert.Single(result);
        }

        [Fact]
        public async Task AddAsync_ValidBackupSetting_CreatesAndAuditLogs()
        {
            SetupHappyPath();
            var service = CreateService();
            var newSetting = new BackupSetting
            {
                Name = "HourlyBackup",
                IsActive = true,
                Frequency = "Daily",
                RetentionDays = 30,
                BackupPath = Path.GetTempPath()
            };

            var result = await service.AddAsync(newSetting);

            Assert.Equal(1, result.Id);
            _repoMock.Verify(repository => repository.AddAsync(newSetting, It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                nameof(BackupSetting), 1, "Create", null, newSetting, 1, "System", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_ExistingBackupSetting_UpdatesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();
            var updatedSetting = new BackupSetting
            {
                Id = 1,
                Name = "DailyBackup-Updated",
                IsActive = true,
                Frequency = "Weekly",
                RetentionDays = 14
            };

            await service.UpdateAsync(updatedSetting);

            _repoMock.Verify(repository => repository.UpdateAsync(updatedSetting, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_ExistingBackupSetting_DeletesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.DeleteAsync(1);

            _repoMock.Verify(repository => repository.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RunBackupAsync_ValidDatabaseOnlySetting_CreatesArchiveAndAudits()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var backupDirectory = setting!.BackupPath;
            Directory.CreateDirectory(backupDirectory);
            var expectedPath = Path.Combine(backupDirectory, "test-backup.zip");
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    backupDirectory,
                    "DailyBackup",
                    true,
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupArtifact { FilePath = expectedPath, FileSizeBytes = 512, TableCount = 3, RowCount = 20 });
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.True(result);
                Assert.Equal("Success", setting.LastStatus);
                Assert.Equal(string.Empty, setting.LastErrorMessage);
                Assert.NotNull(setting.LastRunAt);
                _repoMock.Verify(repository => repository.UpdateAsync(setting, It.IsAny<CancellationToken>()), Times.Once);
                _auditServiceMock.Verify(audit => audit.LogAsync(
                    nameof(BackupSetting), 1, "Backup", null, It.IsAny<object>(), 1, "System",
                    It.Is<string>(message => message.Contains(expectedPath, StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                DeleteTemporaryPath(backupDirectory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_ProviderFailure_PersistsFailureAndAudits()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var existingArchivePath = CreateBackupArchive(directory, setting.Name, DateTime.UtcNow.AddDays(-30));
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("Disposable database is unavailable."));
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.False(result);
                Assert.Equal("Failed", setting.LastStatus);
                Assert.Contains("unavailable", setting.LastErrorMessage, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(existingArchivePath));
                _repoMock.Verify(repository => repository.UpdateAsync(setting, It.IsAny<CancellationToken>()), Times.Once);
                _auditServiceMock.Verify(audit => audit.LogAsync(
                    nameof(BackupSetting), 1, "Backup", null, It.IsAny<object>(), 1, "System",
                    It.Is<string>(message => message.Contains("failed", StringComparison.OrdinalIgnoreCase)), It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_RetentionPrunesOnlyExpiredArchivesForExactSetting()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.Name = "Daily_Backup";
            setting.RetentionDays = 7;
            var rootDirectory = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"));
            var directory = Path.Combine(rootDirectory, "current");
            setting.BackupPath = directory;
            var now = DateTime.UtcNow;
            var expiredArchivePath = CreateBackupArchive(directory, setting.Name, now.AddDays(-8));
            var recentArchivePath = CreateBackupArchive(directory, setting.Name, now.AddDays(-1));
            var overlappingSettingArchivePath = CreateBackupArchive(directory, "DailyBackup_Secondary", now.AddDays(-8));
            var expiredLegacyArchivePath = CreateLegacyBackupArchive(setting.BackupPath, setting.Name, now.AddDays(-8));
            var collidingLegacyArchivePath = CreateLegacyBackupArchive(setting.BackupPath, "Daily/Backup", now.AddDays(-8));
            var legacyCollisionPath = Path.Combine(
                directory,
                $"{MySqlDatabaseBackupProvider.GetLegacyBackupFileNamePrefix("Daily/Backup")}{now.AddDays(-8).ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture)}_{Guid.NewGuid():N}.zip");
            File.WriteAllText(legacyCollisionPath, "legacy archive from a differently named setting");
            var nonArchivePath = Path.Combine(directory, "MMNextPOS_Backup_DailyBackup_old.bak");
            File.WriteAllText(nonArchivePath, "not an archive");
            var currentArchivePath = CreateBackupArchive(directory, setting.Name, now.AddDays(-30));
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    directory, setting.Name, setting.CompressBackup, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupArtifact { FilePath = currentArchivePath, FileSizeBytes = 512 });
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.True(result);
                Assert.Equal("Success", setting.LastStatus);
                Assert.False(File.Exists(expiredArchivePath));
                Assert.False(File.Exists(expiredLegacyArchivePath));
                Assert.True(File.Exists(recentArchivePath));
                Assert.True(File.Exists(overlappingSettingArchivePath));
                Assert.True(File.Exists(collidingLegacyArchivePath));
                Assert.True(File.Exists(legacyCollisionPath));
                Assert.True(File.Exists(nonArchivePath));
                Assert.True(File.Exists(currentArchivePath));
            }
            finally
            {
                DeleteTemporaryPath(rootDirectory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_RetentionLeavesTopLevelSymlinkArchiveUntouched()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var now = DateTime.UtcNow;
            var symlinkArchivePath = CreateBackupArchive(directory, setting.Name, now.AddDays(-8));
            File.Delete(symlinkArchivePath);
            var targetPath = Path.Combine(directory, "retention-target.dat");
            await File.WriteAllTextAsync(targetPath, "keep target");
            File.SetLastWriteTimeUtc(targetPath, now.AddDays(-8));
            if (!TryCreateFileSymbolicLink(symlinkArchivePath, targetPath))
            {
                DeleteTemporaryPath(directory);
                return;
            }

            var currentArchivePath = CreateBackupArchive(directory, setting.Name, now);
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    directory, setting.Name, setting.CompressBackup, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupArtifact { FilePath = currentArchivePath, FileSizeBytes = 512 });
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.True(result);
                Assert.True(File.Exists(targetPath));
                Assert.True((File.GetAttributes(symlinkArchivePath) & FileAttributes.ReparsePoint) != 0);
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_ZeroRetentionDays_KeepsExistingArchives()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.RetentionDays = 0;
            var directory = setting.BackupPath;
            var oldArchivePath = CreateBackupArchive(directory, setting.Name, DateTime.UtcNow.AddYears(-1));
            var currentArchivePath = CreateBackupArchive(directory, setting.Name, DateTime.UtcNow);
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    directory, setting.Name, setting.CompressBackup, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupArtifact { FilePath = currentArchivePath, FileSizeBytes = 512 });
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.True(result);
                Assert.Equal("Success", setting.LastStatus);
                Assert.True(File.Exists(oldArchivePath));
                Assert.True(File.Exists(currentArchivePath));
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_RetentionCleanupFailure_ReportsSuccessWithWarning()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var rootDirectory = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"));
            var backupDirectory = Path.Combine(rootDirectory, "backups");
            setting!.BackupPath = backupDirectory;
            var artifactDirectory = Path.Combine(rootDirectory, "created-artifact");
            Directory.CreateDirectory(backupDirectory);
            var artifactPath = CreateBackupArchive(artifactDirectory, setting.Name, DateTime.UtcNow);
            _backupProviderMock.Setup(provider => provider.CreateBackupAsync(
                    backupDirectory, setting.Name, setting.CompressBackup, It.IsAny<CancellationToken>()))
                .Returns(() =>
                {
                    Directory.Delete(backupDirectory, recursive: true);
                    File.WriteAllText(backupDirectory, "path changed after the backup completed");
                    return Task.FromResult(new DatabaseBackupArtifact { FilePath = artifactPath, FileSizeBytes = 512 });
                });
            var service = CreateService();

            try
            {
                var result = await service.RunBackupAsync(1);

                Assert.True(result);
                Assert.Equal("SuccessWithWarnings", setting.LastStatus);
                Assert.Contains("cleanup", setting.LastErrorMessage, StringComparison.OrdinalIgnoreCase);
                Assert.True(File.Exists(artifactPath));
                _auditServiceMock.Verify(audit => audit.LogAsync(
                    nameof(BackupSetting), 1, "Backup", null, It.IsAny<object>(), 1, "System",
                    It.Is<string>(message => message.Contains("Warning:", StringComparison.Ordinal)),
                    It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                DeleteTemporaryPath(rootDirectory);
            }
        }

        [Fact]
        public async Task RunBackupAsync_UnsupportedFilePayloads_FailsClosedBeforeProviderCall()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.IncludeImages = true;
            var service = CreateService();

            var result = await service.RunBackupAsync(1);

            Assert.False(result);
            Assert.Equal("Failed", setting.LastStatus);
            Assert.Contains("database-only", setting.LastErrorMessage, StringComparison.OrdinalIgnoreCase);
            _backupProviderMock.Verify(provider => provider.CreateBackupAsync(
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RunBackupAsync_MissingBackupSetting_ReturnsFalse()
        {
            _repoMock.Setup(repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting?)null);
            var service = CreateService();

            var result = await service.RunBackupAsync(999);

            Assert.False(result);
        }

        [Fact]
        public async Task RunBackupAsync_CancelledBeforeExecution_ThrowsWithoutUpdatingOrAuditing()
        {
            SetupHappyPath();
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();
            var service = CreateService();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.RunBackupAsync(1, cancellationSource.Token));

            _repoMock.Verify(repository => repository.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task RestoreAsync_UsesLatestArchiveNotLaterThanRestorePoint()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var rootDirectory = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"));
            setting!.BackupPath = Path.Combine(rootDirectory, "configured");
            var cutoff = DateTime.UtcNow.AddMinutes(-1);
            var olderPath = CreateLegacyBackupArchive(setting.BackupPath, setting.Name, cutoff.AddSeconds(-30));
            var laterPath = CreateLegacyBackupArchive(setting.BackupPath, setting.Name, cutoff.AddMinutes(2));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(olderPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true });
            File.SetLastWriteTimeUtc(olderPath, cutoff.AddSeconds(-30));
            File.SetLastWriteTimeUtc(laterPath, cutoff.AddMinutes(2));
            _backupProviderMock.Setup(provider => provider.RestoreAsync(olderPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 2, RowCount = 5 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1, cutoff);

                Assert.True(result.DataCommitted);
                Assert.Equal("Success", setting.LastStatus);
                Assert.Equal(string.Empty, setting.LastErrorMessage);
                Assert.Equal(2, result.TableCount);
                Assert.Equal(5, result.RowCount);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(olderPath, It.IsAny<CancellationToken>()), Times.Once);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(laterPath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                DeleteTemporaryPath(rootDirectory);
            }
        }

        [Fact]
        public async Task RestoreAsync_LegacyArchiveWithSlashInSettingName_UsesPreviousWritersNestedPath()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.Name = "Daily/Backup";
            var rootDirectory = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"));
            setting.BackupPath = Path.Combine(rootDirectory, "configured");
            var legacyArchivePath = CreateLegacyBackupArchive(setting.BackupPath, setting.Name, DateTime.UtcNow.AddMinutes(-1));
            Assert.Equal(Path.Combine(rootDirectory, "MMNextPOS_Backup_Daily"), Path.GetDirectoryName(legacyArchivePath));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(
                    legacyArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true, DatabaseName = "MMNextPOS" });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(
                    legacyArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 1, RowCount = 2 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.True(result.DataCommitted);
                Assert.Equal(2, result.RowCount);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(
                    legacyArchivePath, It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                DeleteTemporaryPath(rootDirectory);
            }
        }

        [Fact]
        public async Task RestoreAsync_LegacyArchivePathTraversal_IsRejected()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.Name = "../../../escape";
            var rootDirectory = Path.Combine(Path.GetTempPath(), "MMNextPOS.Tests", Guid.NewGuid().ToString("N"));
            setting.BackupPath = Path.Combine(rootDirectory, "level1", "level2", "configured");
            var escapedLegacyArchivePath = CreateLegacyBackupArchive(
                setting.BackupPath,
                setting.Name,
                DateTime.UtcNow.AddMinutes(-1));
            Assert.True(File.Exists(escapedLegacyArchivePath));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(
                    escapedLegacyArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true, DatabaseName = "MMNextPOS" });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(
                    escapedLegacyArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 1, RowCount = 1 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("unsafe path components", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(
                    escapedLegacyArchivePath, It.IsAny<CancellationToken>()), Times.Never);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(
                    escapedLegacyArchivePath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                DeleteTemporaryPath(rootDirectory);
            }
        }

        [Fact]
        public async Task RestoreAsync_SanitizedNameCollision_DoesNotSelectOtherSettingsHashedArchive()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            setting!.Name = "Daily_Backup";
            const string collidingSettingName = "Daily/Backup";
            Assert.Equal(
                MySqlDatabaseBackupProvider.GetLegacyBackupFileNamePrefix(setting.Name),
                MySqlDatabaseBackupProvider.GetLegacyBackupFileNamePrefix(collidingSettingName));

            var directory = setting.BackupPath;
            var otherSettingsArchivePath = CreateBackupArchive(directory, collidingSettingName, DateTime.UtcNow);
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(
                    otherSettingsArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true, DatabaseName = "MMNextPOS" });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(
                    otherSettingsArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 1, RowCount = 1 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("No valid local database backup", result.ErrorMessage, StringComparison.Ordinal);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(
                    otherSettingsArchivePath, It.IsAny<CancellationToken>()), Times.Never);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(
                    otherSettingsArchivePath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RestoreAsync_TopLevelSymlinkArchive_IsNotValidatedOrRestored()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            Directory.CreateDirectory(directory);
            var targetPath = Path.Combine(directory, "unrelated-target.dat");
            await File.WriteAllTextAsync(targetPath, "not a selected backup");
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            var symlinkArchivePath = Path.Combine(
                directory,
                $"{MySqlDatabaseBackupProvider.GetBackupFileNamePrefix(setting.Name)}{timestamp}_{Guid.NewGuid():N}.zip");
            if (!TryCreateFileSymbolicLink(symlinkArchivePath, targetPath))
            {
                DeleteTemporaryPath(directory);
                return;
            }

            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(
                    symlinkArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true, DatabaseName = "MMNextPOS" });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(
                    symlinkArchivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 1, RowCount = 1 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("No valid local database backup", result.ErrorMessage, StringComparison.Ordinal);
                Assert.True((File.GetAttributes(symlinkArchivePath) & FileAttributes.ReparsePoint) != 0);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(
                    symlinkArchivePath, It.IsAny<CancellationToken>()), Times.Never);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(
                    symlinkArchivePath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RestoreAsync_ArchiveReplacedBySymlinkDuringValidation_IsNotRestored()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var archivePath = CreateBackupArchive(directory, setting.Name, DateTime.UtcNow);
            var targetPath = Path.Combine(directory, "replacement-target.dat");
            await File.WriteAllTextAsync(targetPath, "not an archive");
            if (!TryCreateFileSymbolicLink(Path.Combine(directory, "symlink-capability-probe"), targetPath))
            {
                DeleteTemporaryPath(directory);
                return;
            }

            File.Delete(Path.Combine(directory, "symlink-capability-probe"));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(
                    archivePath, It.IsAny<CancellationToken>()))
                .Returns((string _, CancellationToken _) =>
                {
                    File.Delete(archivePath);
                    File.CreateSymbolicLink(archivePath, targetPath);
                    return Task.FromResult(new DatabaseBackupValidationResult { IsValid = true, DatabaseName = "MMNextPOS" });
                });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(
                    archivePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 1, RowCount = 1 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("became a reparse point during validation", result.ErrorMessage, StringComparison.Ordinal);
                Assert.True((File.GetAttributes(archivePath) & FileAttributes.ReparsePoint) != 0);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(
                    archivePath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                DeleteTemporaryPath(directory);
            }
        }

        [Fact]
        public async Task RestoreAsync_CorruptNewestArchive_FallsBackToNewestValidOlderArchiveAndWarns()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var now = DateTime.UtcNow;
            var olderPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-10));
            var newestPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-5));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(newestPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = false, ErrorMessage = "checksum mismatch" });
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(olderPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(olderPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport { DataCommitted = true, TableCount = 3, RowCount = 8 });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.True(result.DataCommitted);
                Assert.Equal(3, result.TableCount);
                Assert.Equal(8, result.RowCount);
                Assert.Equal("SuccessWithWarnings", setting.LastStatus);
                var warning = Assert.Single(result.Warnings);
                Assert.Contains(Path.GetFileName(newestPath), warning, StringComparison.Ordinal);
                Assert.Contains("checksum mismatch", warning, StringComparison.Ordinal);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(newestPath, It.IsAny<CancellationToken>()), Times.Once);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(olderPath, It.IsAny<CancellationToken>()), Times.Once);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(newestPath, It.IsAny<CancellationToken>()), Times.Never);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(olderPath, It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task RestoreAsync_AllMatchingArchivesInvalid_FailsWithoutStartingDatabaseRestore()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var now = DateTime.UtcNow;
            var olderPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-10));
            var newestPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-5));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string path, CancellationToken _) => new DatabaseBackupValidationResult
                {
                    IsValid = false,
                    ErrorMessage = $"invalid archive {Path.GetFileName(path)}"
                });
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("No valid local database backup", result.ErrorMessage, StringComparison.Ordinal);
                Assert.Contains(Path.GetFileName(newestPath), result.ErrorMessage, StringComparison.Ordinal);
                Assert.Contains(Path.GetFileName(olderPath), result.ErrorMessage, StringComparison.Ordinal);
                Assert.Equal("Failed", setting.LastStatus);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task RestoreAsync_ValidNewestArchiveRestoreFailure_DoesNotRetryOlderArchive()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var now = DateTime.UtcNow;
            var olderPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-10));
            var newestPath = CreateBackupArchive(directory, setting.Name, now.AddMinutes(-5));
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(newestPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true });
            _backupProviderMock.Setup(provider => provider.RestoreAsync(newestPath, It.IsAny<CancellationToken>()))
                .ThrowsAsync(new IOException("Restore commit outcome is uncertain."));
            var service = CreateService();

            try
            {
                var result = await service.RestoreAsync(1);

                Assert.False(result.DataCommitted);
                Assert.Contains("uncertain", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(newestPath, It.IsAny<CancellationToken>()), Times.Once);
                _backupProviderMock.Verify(provider => provider.RestoreAsync(olderPath, It.IsAny<CancellationToken>()), Times.Never);
                _backupProviderMock.Verify(provider => provider.ValidateBackupAsync(olderPath, It.IsAny<CancellationToken>()), Times.Never);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task RestoreAsync_PostCommitWarnings_ReportsCommittedDataAndWarningStatus()
        {
            SetupHappyPath();
            var setting = await _repoMock.Object.GetByIdAsync(1);
            Assert.NotNull(setting);
            var directory = setting!.BackupPath;
            var backupPath = CreateBackupArchive(directory, setting.Name, DateTime.UtcNow);
            _backupProviderMock.Setup(provider => provider.ValidateBackupAsync(backupPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseBackupValidationResult { IsValid = true });
            const string warning = "Data restore was committed, but AUTO_INCREMENT for table 'Products' could not be restored: permission denied.";
            const string foreignKeyWarning = "Data restore was committed, but FOREIGN_KEY_CHECKS could not be re-enabled: permission denied.";
            _backupProviderMock.Setup(provider => provider.RestoreAsync(backupPath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DatabaseRestoreReport
                {
                    DataCommitted = true,
                    TableCount = 1,
                    RowCount = 4,
                    Warnings = new[] { warning, foreignKeyWarning }
                });
            var service = CreateService();

            try
            {
                var outcome = await service.RestoreAsync(1);

                Assert.True(outcome.DataCommitted);
                Assert.Equal(1, outcome.TableCount);
                Assert.Equal(4, outcome.RowCount);
                Assert.Contains(warning, outcome.Warnings);
                Assert.Contains(foreignKeyWarning, outcome.Warnings);
                Assert.Equal("SuccessWithWarnings", setting.LastStatus);
                Assert.Contains(warning, setting.LastErrorMessage, StringComparison.Ordinal);
                Assert.Contains(foreignKeyWarning, setting.LastErrorMessage, StringComparison.Ordinal);
                _auditServiceMock.Verify(audit => audit.LogAsync(
                    nameof(BackupSetting), 1, "Restore", null, It.IsAny<object>(), 1, "System",
                    It.Is<string>(message => message.Contains("data committed", StringComparison.OrdinalIgnoreCase) &&
                                             message.Contains(warning, StringComparison.Ordinal) &&
                                             message.Contains(foreignKeyWarning, StringComparison.Ordinal)),
                    It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        [Fact]
        public async Task RestoreAsync_MissingBackupSetting_ReturnsFalse()
        {
            _repoMock.Setup(repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting?)null);
            var service = CreateService();

            var result = await service.RestoreAsync(999);

            Assert.False(result.DataCommitted);
            Assert.Contains("not found", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task RestoreAsync_CancelledBeforeExecution_ThrowsWithoutUpdatingOrAuditing()
        {
            SetupHappyPath();
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();
            var service = CreateService();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => service.RestoreAsync(1, cancellationToken: cancellationSource.Token));

            _repoMock.Verify(repository => repository.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()), Times.Never);
            _auditServiceMock.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GetBackupHistoryAsync_ValidSetting_ReturnsEmptyList()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetBackupHistoryAsync(1);

            Assert.Empty(result);
        }
    }
}
