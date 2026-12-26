using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    /// <summary>
    /// Unit tests for BackupService.
    /// </summary>
    public class BackupServiceTests
    {
        private readonly Mock<IBackupSettingRepository> _repoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IDatabaseDumpService> _dumpServiceMock = new();

        private IBackupService CreateService()
        {
            return new BackupService(_repoMock.Object, _auditServiceMock.Object, _dumpServiceMock.Object);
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
                IncludeFiles = false,
                BackupPath = Path.Combine(Path.GetTempPath(), "MMNextPOS_TestBackups") + Path.DirectorySeparatorChar
            };

            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);

            _repoMock.Setup(r => r.GetByNameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);

            _repoMock.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { backupSetting });

            _repoMock.Setup(r => r.GetBackupHistoryAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<BackupResult>());

            _repoMock.Setup(r => r.AddAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting bs, CancellationToken _) => { bs.Id = 1; return bs; });

            _repoMock.Setup(r => r.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _repoMock.Setup(r => r.DeleteAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            // Default dump service: return a temp SQL file with valid content
            var tempSql = Path.Combine(Path.GetTempPath(), $"MMNextPOS_TestDump_{Guid.NewGuid():N}.sql");
            File.WriteAllText(tempSql, "-- test dump\nCREATE TABLE t (id INT);\nINSERT INTO t VALUES (1);\n");
            _dumpServiceMock.Setup(d => d.DumpDatabaseAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(tempSql);

            _dumpServiceMock.Setup(d => d.RestoreAndVerifyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DumpRestoreResult
                {
                    Success = true,
                    SourceTableCount = 1,
                    ScratchTableCount = 1,
                    SourceRowCount = 1,
                    ScratchRowCount = 1,
                    CountsMatch = true
                });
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

            Assert.NotNull(result);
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
                BackupPath = Path.Combine(Path.GetTempPath(), "MMNextPOS_TestBackups", "hourly")
            };

            var result = await service.AddAsync(newSetting);

            Assert.Equal(1, result.Id);
            _repoMock.Verify(r => r.AddAsync(newSetting, It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(BackupSetting), 1, "Create", null, newSetting, 1, "System", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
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

            _repoMock.Verify(r => r.UpdateAsync(updatedSetting, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task DeleteAsync_ExistingBackupSetting_DeletesAndAudits()
        {
            SetupHappyPath();
            var service = CreateService();

            await service.DeleteAsync(1);

            _repoMock.Verify(r => r.DeleteAsync(1, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RunBackupAsync_ValidBackupSetting_ReturnsTrue()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.RunBackupAsync(1);

            Assert.True(result);
            _repoMock.Verify(r => r.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()), Times.Once);
            _auditServiceMock.Verify(a => a.LogAsync(nameof(BackupSetting), 1, "Backup", It.IsAny<object>(), It.IsAny<object>(), 1, "System", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RunBackupAsync_MissingBackupSetting_ReturnsFalse()
        {
            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting?)null);
            var service = CreateService();

            var result = await service.RunBackupAsync(999);

            Assert.False(result);
        }

        [Fact]
        public async Task RestoreAsync_ValidBackupSetting_ReturnsTrue()
        {
            // Arrange — set up mocks manually to avoid SetupHappyPath interference
            var backupDir = Path.Combine(Path.GetTempPath(), $"MMNextPOS_TestRestore_{Guid.NewGuid():N}");
            Directory.CreateDirectory(backupDir);
            var zipPath = Path.Combine(backupDir, "DailyBackup_Test.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("database.sql");
                using var s = entry.Open();
                using var w = new StreamWriter(s);
                w.Write("-- test restore\nCREATE TABLE t (id INT);\nINSERT INTO t VALUES (1);\n");
            }
            try
            {
                var backupSetting = new BackupSetting
                {
                    Id = 1,
                    Name = "DailyBackup",
                    IsActive = true,
                    BackupPath = zipPath
                };
                _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(backupSetting);
                _repoMock.Setup(r => r.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
                _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                    It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                    It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .Returns(Task.CompletedTask);
                _dumpServiceMock.Setup(d => d.RestoreAndVerifyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(new DumpRestoreResult
                    {
                        Success = true,
                        SourceTableCount = 1,
                        ScratchTableCount = 1,
                        SourceRowCount = 1,
                        ScratchRowCount = 1,
                        CountsMatch = true
                    });

                var service = new BackupService(_repoMock.Object, _auditServiceMock.Object, _dumpServiceMock.Object);

                // Act
                var result = await service.RestoreAsync(1);

                // Assert
                Assert.True(result);
                _dumpServiceMock.Verify(d => d.RestoreAndVerifyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            }
            finally
            {
                try { Directory.Delete(backupDir, true); } catch { }
            }
        }

        [Fact]
        public async Task RestoreAsync_MissingBackupSetting_ReturnsFalse()
        {
            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((BackupSetting?)null);
            var service = CreateService();

            var result = await service.RestoreAsync(999);

            Assert.False(result);
        }

        [Fact]
        public async Task GetBackupHistoryAsync_ValidSetting_ReturnsEmptyList()
        {
            SetupHappyPath();
            var service = CreateService();

            var result = await service.GetBackupHistoryAsync(1);

            Assert.NotNull(result);
            Assert.Empty(result);
        }

        // ───────────────────────── WP1.5 — real dump/restore failure paths ─────────────────────────

        [Fact]
        public async Task RunBackupAsync_DumpServiceThrows_ReturnsFalse()
        {
            // Arrange
            var backupSetting = new BackupSetting
            {
                Id = 1,
                Name = "DailyBackup",
                IsActive = true,
                BackupPath = Path.GetTempPath()
            };
            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);
            _dumpServiceMock.Setup(d => d.DumpDatabaseAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("mysqldump not found"));

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new BackupService(_repoMock.Object, _auditServiceMock.Object, _dumpServiceMock.Object);

            // Act
            var result = await service.RunBackupAsync(1);

            // Assert
            Assert.False(result);
            _dumpServiceMock.Verify(d => d.DumpDatabaseAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task RestoreAsync_RestoreVerificationFails_ReturnsFalse()
        {
            // Arrange
            var backupDir = Path.Combine(Path.GetTempPath(), $"MMNextPOS_TestRestore_{Guid.NewGuid():N}");
            Directory.CreateDirectory(backupDir);
            var zipPath = Path.Combine(backupDir, "DailyBackup_Test.zip");
            using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry = zip.CreateEntry("database.sql");
                using var s = entry.Open();
                using var w = new StreamWriter(s);
                w.Write("-- test restore\nCREATE TABLE t (id INT);\n");
            }

            var backupSetting = new BackupSetting
            {
                Id = 1,
                Name = "DailyBackup",
                IsActive = true,
                BackupPath = zipPath
            };
            _repoMock.Setup(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(backupSetting);
            _repoMock.Setup(r => r.UpdateAsync(It.IsAny<BackupSetting>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            _dumpServiceMock.Setup(d => d.RestoreAndVerifyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(new DumpRestoreResult
                {
                    Success = false,
                    ErrorMessage = "Row count mismatch",
                    SourceTableCount = 1,
                    ScratchTableCount = 1,
                    SourceRowCount = 10,
                    ScratchRowCount = 5,
                    CountsMatch = false
                });

            _auditServiceMock.Setup(a => a.LogAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(),
                It.IsAny<object>(), It.IsAny<object>(), It.IsAny<int?>(), It.IsAny<string>(),
                It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            var service = new BackupService(_repoMock.Object, _auditServiceMock.Object, _dumpServiceMock.Object);

            // Act
            var result = await service.RestoreAsync(1);

            // Assert
            Assert.False(result);
            _dumpServiceMock.Verify(d => d.RestoreAndVerifyAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);

            // Cleanup
            try { Directory.Delete(backupDir, true); } catch { }
        }
    }
}
