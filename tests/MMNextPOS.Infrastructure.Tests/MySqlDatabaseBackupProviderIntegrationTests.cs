using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Infrastructure;
using MySqlConnector;
using Testcontainers.MySql;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class MySqlDatabaseBackupProviderIntegrationTests : IAsyncLifetime
    {
        private const string ProbeTableName = "BackupRecoveryProbe";
        private const string MissingProbeTableName = "BackupRecoveryProbeMissing";
        private readonly string _databaseName = "mmnextpos_backup_recovery_test";
        private MySqlContainer _container = null!;
        private string _connectionString = string.Empty;

        public async Task InitializeAsync()
        {
            Assert.True(
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MMNEXTPOS_CONNECTION_STRING")),
                "These backup integration tests must use their disposable MySQL container; MMNEXTPOS_CONNECTION_STRING must be unset.");

            _container = new MySqlBuilder()
                .WithDatabase(_databaseName)
                .WithUsername("test")
                .WithPassword("test")
                .WithImage("mysql:8.0")
                .WithCleanUp(true)
                .Build();

            await _container.StartAsync();
            var connectionStringBuilder = new MySqlConnectionStringBuilder(_container.GetConnectionString())
            {
                ConnectionReset = false,
                MaximumPoolSize = 1
            };
            _connectionString = connectionStringBuilder.ConnectionString;
        }

        public async Task DisposeAsync()
        {
            if (_container != null)
            {
                await _container.DisposeAsync();
            }
        }

        [Fact]
        public async Task BackupAndRestore_RecreatesDroppedTableAndRestoresTypedRows()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();
            var expectedText = "O'Neil; café\nsecond line";
            var expectedAmount = 1234.56m;
            var expectedDate = new DateTime(2026, 11, 28, 9, 42, 13, DateTimeKind.Unspecified).AddTicks(4560);
            var expectedPayload = new byte[] { 0, 1, 17, 127, 128, 255 };

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
    DisplayText VARCHAR(255) NOT NULL,
    Amount DECIMAL(12, 2) NOT NULL,
    IsActive BOOLEAN NOT NULL,
    CreatedAt DATETIME(6) NOT NULL,
    Payload LONGBLOB NULL,
    OptionalText VARCHAR(80) NULL,
    PRIMARY KEY (Id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync(
                        $@"INSERT INTO `{ProbeTableName}` (DisplayText, Amount, IsActive, CreatedAt, Payload, OptionalText)
VALUES (@DisplayText, @Amount, @IsActive, @CreatedAt, @Payload, NULL)",
                        new
                        {
                            DisplayText = expectedText,
                            Amount = expectedAmount,
                            IsActive = true,
                            CreatedAt = expectedDate,
                            Payload = expectedPayload
                        });
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Disposable recovery", compress: true);

                Assert.True(File.Exists(artifact.FilePath));
                Assert.True(artifact.FileSizeBytes > 0);
                Assert.Equal(1, artifact.TableCount);
                Assert.Equal(1, artifact.RowCount);
                var validation = await MySqlDatabaseBackupProvider.ValidateBackupArchiveAsync(artifact.FilePath);
                Assert.True(validation.IsValid, validation.ErrorMessage);
                Assert.Equal(_databaseName, validation.DatabaseName);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"DROP TABLE `{ProbeTableName}`");
                }

                var report = await provider.RestoreAsync(artifact.FilePath);

                Assert.Equal(1, report.TableCount);
                Assert.Equal(1, report.RowCount);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var restored = await connection.QuerySingleAsync<RestoredProbeRow>(
                        $"SELECT Id, DisplayText, Amount, IsActive, CreatedAt, Payload, OptionalText FROM `{ProbeTableName}`");
                    Assert.Equal(1UL, restored.Id);
                    Assert.Equal(expectedText, restored.DisplayText);
                    Assert.Equal(expectedAmount, restored.Amount);
                    Assert.True(restored.IsActive);
                    Assert.Equal(expectedDate, restored.CreatedAt);
                    Assert.Equal(expectedPayload, restored.Payload);
                    Assert.Null(restored.OptionalText);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_TargetTriggerRefusesBeforeChangingCurrentData()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'backup')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Target trigger check", compress: false);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"UPDATE `{ProbeTableName}` SET DisplayText = 'current' WHERE Id = 1");
                    await connection.ExecuteAsync($@"
CREATE TRIGGER `BackupRecoveryProbe_BeforeInsert`
BEFORE INSERT ON `{ProbeTableName}`
FOR EACH ROW
SET NEW.DisplayText = 'triggered'");
                }

                var exception = await Assert.ThrowsAsync<NotSupportedException>(() => provider.RestoreAsync(artifact.FilePath));

                Assert.Contains("triggers", exception.Message, StringComparison.OrdinalIgnoreCase);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var currentValue = await connection.QuerySingleAsync<string>(
                        $"SELECT DisplayText FROM `{ProbeTableName}` WHERE Id = 1");
                    Assert.Equal("current", currentValue);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_SchemaMismatchRefusesBeforeChangingCurrentData()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'before')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Schema check", compress: false);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"ALTER TABLE `{ProbeTableName}` ADD COLUMN NewField VARCHAR(40) NULL");
                    await connection.ExecuteAsync($"UPDATE `{ProbeTableName}` SET DisplayText = 'after'");
                }

                var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => provider.RestoreAsync(artifact.FilePath));

                Assert.Contains("schema", exception.Message, StringComparison.OrdinalIgnoreCase);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var currentValue = await connection.QuerySingleAsync<string>(
                        $"SELECT DisplayText FROM `{ProbeTableName}` WHERE Id = 1");
                    Assert.Equal("after", currentValue);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_TamperedArchiveFailsBeforeChangingCurrentData()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'before')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Checksum check", compress: false);
                var corruptedPath = Path.Combine(backupDirectory, "tampered.zip");
                File.Copy(artifact.FilePath, corruptedPath);
                using (var archive = ZipFile.Open(corruptedPath, ZipArchiveMode.Update))
                {
                    var dataEntry = archive.GetEntry("data/000000.ndjson");
                    Assert.NotNull(dataEntry);
                    var entryName = dataEntry!.FullName;
                    dataEntry.Delete();
                    var replacement = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
                    await using var stream = replacement.Open();
                    var tamperedRow = Encoding.UTF8.GetBytes("[{\"kind\":\"int32\",\"value\":\"1\"},{\"kind\":\"string\",\"value\":\"tampered\"}]\n");
                    await stream.WriteAsync(tamperedRow);
                }

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"UPDATE `{ProbeTableName}` SET DisplayText = 'after' WHERE Id = 1");
                }

                var exception = await Assert.ThrowsAsync<InvalidDataException>(() => provider.RestoreAsync(corruptedPath));

                Assert.Contains("checksum", exception.Message, StringComparison.OrdinalIgnoreCase);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var currentValue = await connection.QuerySingleAsync<string>(
                        $"SELECT DisplayText FROM `{ProbeTableName}` WHERE Id = 1");
                    Assert.Equal("after", currentValue);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_RejectsInnoDbMetadataWhenCreateSqlUsesMyIsamBeforeCreatingMissingTable()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'snapshot')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Engine validation", compress: false);
                var tamperedPath = Path.Combine(backupDirectory, "tampered-engine.zip");
                File.Copy(artifact.FilePath, tamperedPath);
                ReplaceArchiveCreateSqlWithMyIsam(tamperedPath);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"DROP TABLE `{ProbeTableName}`");
                }

                var exception = await Assert.ThrowsAsync<InvalidDataException>(() => provider.RestoreAsync(tamperedPath));

                Assert.Contains("schema", exception.Message, StringComparison.OrdinalIgnoreCase);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var tableCount = await connection.QuerySingleAsync<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @TableName",
                        new { TableName = ProbeTableName });
                    Assert.Equal(0, tableCount);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_InsertConstraintFailureRollsBackDeletedRows()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'snapshot')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Rollback check", compress: false);
                var invalidRestorePath = Path.Combine(backupDirectory, "duplicate-primary-key.zip");
                File.Copy(artifact.FilePath, invalidRestorePath);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"UPDATE `{ProbeTableName}` SET Id = 2, DisplayText = 'current' WHERE Id = 1");
                }

                ReplaceArchiveRowsWithDuplicatePrimaryKey(invalidRestorePath);
                var validation = await MySqlDatabaseBackupProvider.ValidateBackupArchiveAsync(invalidRestorePath);
                Assert.True(validation.IsValid, validation.ErrorMessage);
                Assert.Equal(2, validation.RowCount);

                await Assert.ThrowsAsync<MySqlException>(() => provider.RestoreAsync(invalidRestorePath));

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var restoredState = await connection.QuerySingleAsync<RestoredIntegerProbeRow>(
                        $"SELECT Id, DisplayText FROM `{ProbeTableName}`");
                    Assert.Equal(2, restoredState.Id);
                    Assert.Equal("current", restoredState.DisplayText);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_MissingTableDuplicateKeyFailureRemovesCreatedTableAndPreservesExistingData()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($@"
CREATE TABLE `{MissingProbeTableName}` (
    Id INT NOT NULL PRIMARY KEY,
    DisplayText VARCHAR(80) NOT NULL
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (Id, DisplayText) VALUES (1, 'snapshot')");
                    await connection.ExecuteAsync($"INSERT INTO `{MissingProbeTableName}` (Id, DisplayText) VALUES (1, 'missing snapshot')");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Missing table rollback", compress: false);
                Assert.Equal(2, artifact.TableCount);
                Assert.Equal(2, artifact.RowCount);

                var invalidRestorePath = Path.Combine(backupDirectory, "missing-table-duplicate-primary-key.zip");
                File.Copy(artifact.FilePath, invalidRestorePath);
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"UPDATE `{ProbeTableName}` SET Id = 2, DisplayText = 'current' WHERE Id = 1");
                    await connection.ExecuteAsync($"DROP TABLE `{MissingProbeTableName}`");
                }

                ReplaceArchiveRowsWithDuplicatePrimaryKey(invalidRestorePath, tableIndex: 1);
                var validation = await MySqlDatabaseBackupProvider.ValidateBackupArchiveAsync(invalidRestorePath);
                Assert.True(validation.IsValid, validation.ErrorMessage);
                Assert.Equal(3, validation.RowCount);

                await Assert.ThrowsAsync<MySqlException>(() => provider.RestoreAsync(invalidRestorePath));

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    var missingTableCount = await connection.QuerySingleAsync<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @TableName",
                        new { TableName = MissingProbeTableName });
                    Assert.Equal(0, missingTableCount);

                    var currentRow = await connection.QuerySingleAsync<RestoredIntegerProbeRow>(
                        $"SELECT Id, DisplayText FROM `{ProbeTableName}`");
                    Assert.Equal(2, currentRow.Id);
                    Assert.Equal("current", currentRow.DisplayText);

                    var foreignKeyChecks = await connection.QuerySingleAsync<int>("SELECT @@FOREIGN_KEY_CHECKS");
                    Assert.Equal(1, foreignKeyChecks);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        [Fact]
        public async Task Restore_RestoresAutoIncrementCounterFromArchive()
        {
            await ResetDatabaseAsync();
            var backupDirectory = CreateTemporaryBackupDirectory();

            try
            {
                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($@"
CREATE TABLE `{ProbeTableName}` (
    Id INT NOT NULL AUTO_INCREMENT,
    DisplayText VARCHAR(80) NOT NULL,
    PRIMARY KEY (Id)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4");
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (DisplayText) VALUES ('snapshot')");
                    await connection.ExecuteAsync($"ALTER TABLE `{ProbeTableName}` AUTO_INCREMENT = 100");
                }

                var provider = new MySqlDatabaseBackupProvider(_connectionString);
                var artifact = await provider.CreateBackupAsync(backupDirectory, "Auto-increment check", compress: false);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"ALTER TABLE `{ProbeTableName}` AUTO_INCREMENT = 5");
                }

                var report = await provider.RestoreAsync(artifact.FilePath);
                Assert.True(report.DataCommitted);
                Assert.Empty(report.Warnings);
                Assert.Equal(1, report.RowCount);

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync();
                    await connection.ExecuteAsync($"INSERT INTO `{ProbeTableName}` (DisplayText) VALUES ('after restore')");
                    var nextId = await connection.QuerySingleAsync<int>($"SELECT Id FROM `{ProbeTableName}` WHERE DisplayText = 'after restore'");
                    Assert.Equal(100, nextId);
                }
            }
            finally
            {
                await ResetDatabaseAsync();
                Directory.Delete(backupDirectory, recursive: true);
            }
        }

        private async Task ResetDatabaseAsync()
        {
            if (string.IsNullOrWhiteSpace(_connectionString))
            {
                return;
            }

            await using var connection = new MySqlConnection(_connectionString);
            await connection.OpenAsync();
            await connection.ExecuteAsync("SET FOREIGN_KEY_CHECKS = 0");
            var tables = (await connection.QueryAsync<string>(@"
SELECT TABLE_NAME
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE'")).ToList();
            foreach (var table in tables)
            {
                var safeName = table.Replace("`", "``", StringComparison.Ordinal);
                await connection.ExecuteAsync($"DROP TABLE IF EXISTS `{safeName}`");
            }
            await connection.ExecuteAsync("SET FOREIGN_KEY_CHECKS = 1");
        }

        private static string CreateTemporaryBackupDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), "MMNextPOS.BackupProvider.Tests", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void ReplaceArchiveRowsWithDuplicatePrimaryKey(string archivePath, int tableIndex = 0)
        {
            var rowBytes = Encoding.UTF8.GetBytes(
                "[{\"kind\":\"int32\",\"value\":\"1\"},{\"kind\":\"string\",\"value\":\"first\"}]\n" +
                "[{\"kind\":\"int32\",\"value\":\"1\"},{\"kind\":\"string\",\"value\":\"duplicate\"}]\n");

            using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Update);
            var manifestEntry = archive.GetEntry("manifest.json")
                ?? throw new InvalidDataException("Test backup has no manifest entry.");
            byte[] manifestBytes;
            using (var manifestStream = manifestEntry.Open())
            using (var buffer = new MemoryStream())
            {
                manifestStream.CopyTo(buffer);
                manifestBytes = buffer.ToArray();
            }

            var manifest = JsonNode.Parse(manifestBytes)
                ?? throw new InvalidDataException("Test backup manifest is invalid.");
            var tables = manifest["tables"]?.AsArray();
            var table = tables != null && tableIndex >= 0 && tableIndex < tables.Count
                ? tables[tableIndex]?.AsObject()
                : null;
            if (table == null)
            {
                throw new InvalidDataException($"Test backup manifest has no table descriptor at index {tableIndex}.");
            }

            table["rowCount"] = 2;
            table["dataSha256"] = Convert.ToHexString(SHA256.HashData(rowBytes));

            ReplaceArchiveEntry(archive, DatabaseBackupArchive.GetDataEntryName(tableIndex), rowBytes);
            ReplaceArchiveEntry(archive, "manifest.json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
        }

        private static void ReplaceArchiveCreateSqlWithMyIsam(string archivePath)
        {
            using var archive = ZipFile.Open(archivePath, ZipArchiveMode.Update);
            var schemaEntryName = DatabaseBackupArchive.GetSchemaEntryName(0);
            var schemaEntry = archive.GetEntry(schemaEntryName)
                ?? throw new InvalidDataException("Test backup has no schema entry.");
            var schema = JsonNode.Parse(ReadArchiveEntry(schemaEntry))
                ?? throw new InvalidDataException("Test backup schema is invalid.");
            var createSql = schema["createSql"]?.GetValue<string>()
                ?? throw new InvalidDataException("Test backup schema has no CREATE TABLE statement.");
            var tamperedCreateSql = createSql.Replace("ENGINE=InnoDB", "ENGINE=MyISAM", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(createSql, tamperedCreateSql, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Test backup schema does not declare ENGINE=InnoDB.");
            }
            schema["engine"] = "InnoDB";
            schema["createSql"] = tamperedCreateSql;
            var schemaBytes = Encoding.UTF8.GetBytes(schema.ToJsonString());

            var manifestEntry = archive.GetEntry("manifest.json")
                ?? throw new InvalidDataException("Test backup has no manifest entry.");
            var manifest = JsonNode.Parse(ReadArchiveEntry(manifestEntry))
                ?? throw new InvalidDataException("Test backup manifest is invalid.");
            var table = manifest["tables"]?.AsArray().FirstOrDefault()?.AsObject()
                ?? throw new InvalidDataException("Test backup manifest has no table descriptor.");
            table["schemaSha256"] = Convert.ToHexString(SHA256.HashData(schemaBytes));

            ReplaceArchiveEntry(archive, schemaEntryName, schemaBytes);
            ReplaceArchiveEntry(archive, "manifest.json", Encoding.UTF8.GetBytes(manifest.ToJsonString()));
        }

        private static byte[] ReadArchiveEntry(ZipArchiveEntry entry)
        {
            using var stream = entry.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            return buffer.ToArray();
        }

        private static void ReplaceArchiveEntry(ZipArchive archive, string entryName, byte[] bytes)
        {
            archive.GetEntry(entryName)?.Delete();
            var entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
            using var stream = entry.Open();
            stream.Write(bytes, 0, bytes.Length);
        }

        private sealed class RestoredProbeRow
        {
            public ulong Id { get; set; }
            public string DisplayText { get; set; } = string.Empty;
            public decimal Amount { get; set; }
            public bool IsActive { get; set; }
            public DateTime CreatedAt { get; set; }
            public byte[] Payload { get; set; } = Array.Empty<byte>();
            public string? OptionalText { get; set; }
        }

        private sealed class RestoredIntegerProbeRow
        {
            public int Id { get; set; }
            public string DisplayText { get; set; } = string.Empty;
        }
    }
}
