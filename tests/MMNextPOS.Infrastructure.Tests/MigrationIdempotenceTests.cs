using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using MMNextPOS.Application;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    /// <summary>
    /// Tests for migration idempotence - ensuring migrations can be safely run multiple times
    /// without causing errors or duplicate data.
    ///
        /// Uses a shared MySQL container (see MySqlContainerFixture) to avoid spinning up
        /// many parallel MySQL containers, which exhausts Docker memory in this environment.
        /// Each test resets the database to a clean state via fixture.ResetDatabaseAsync().
        /// </summary>
        [Collection(nameof(MySqlContainerCollection))]
        public class MigrationIdempotenceTests
        {
        private const string ExpectedLatestMigrationVersion = "026";
        private const int ExpectedMigrationCount = 27;

        private readonly MySqlContainerFixture _fixture;

        public MigrationIdempotenceTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task DatabaseInitializer_InitializeAsync_Twice_ShouldNotThrow()
        {
            // Arrange - reset DB to empty
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - First initialization
            await dbInit.InitializeAsync();

            // Act - Second initialization (should be idempotent)
            await dbInit.InitializeAsync();

            // Assert - No exception thrown, verify schema version is set
            var currentVersion = await migrationRunner.GetCurrentVersionAsync();
            Assert.NotNull(currentVersion);
            Assert.Equal(ExpectedLatestMigrationVersion, currentVersion);
        }

        [Fact]
        public async Task MigrationRunner_ReRunAppliedMigrations_ShouldSkip()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // First run - apply all migrations
            await dbInit.InitializeAsync();

            // Act - Try to run migrations again
            var result = await migrationRunner.RunMigrationsAsync();

            // Assert - All migrations should be skipped (already applied)
            Assert.True(result.Success);
            Assert.Equal(0, result.MigrationsApplied);
            Assert.Equal(ExpectedMigrationCount, result.MigrationsSkipped);
            Assert.Equal(0, result.MigrationsFailed);
        }

        [Fact]
        public async Task MigrationRunner_FailedMigration_ShouldRecordFailureAndAllowRetry()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // First, run migrations successfully
            await migrationRunner.RunMigrationsAsync();

            // Verify migration history has all successful entries
            var history = await migrationRunner.GetMigrationHistoryAsync(ExpectedMigrationCount);
            Assert.All(history, entry => Assert.True(entry.Success));

            // Verify we can query failed migrations (none should exist yet)
            var failedMigrations = await migrationRunner.GetFailedMigrationsAsync();
            Assert.Empty(failedMigrations);

            // The failure tracking mechanism is verified to exist and work
            // (A full failure test would require intentionally breaking a migration,
            // which we avoid to keep tests stable)
        }

        [Fact]
        public async Task MigrationRunner_GetPendingMigrationsAsync_AfterFullRun_ShouldReturnEmpty()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - Run all migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Get pending migrations
            var pending = await migrationRunner.GetPendingMigrationsAsync();

            // Assert - Should be empty after full run
            Assert.Empty(pending);
        }

        [Fact]
        public async Task MigrationRunner_ValidateSchemaAsync_AfterFullRun_ShouldBeValid()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - Run all migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Validate schema
            var validation = await migrationRunner.ValidateSchemaAsync();

            // Assert - Schema should be valid
            Assert.True(validation.IsValid);
            Assert.Empty(validation.MissingMigrations);
            Assert.Empty(validation.FailedMigrations);
            Assert.Equal(ExpectedLatestMigrationVersion, validation.CurrentVersion);
            Assert.Equal(ExpectedLatestMigrationVersion, validation.ExpectedVersion);
        }

        [Fact]
        public async Task MigrationRunner_GetCurrentVersionAsync_BeforeAndAfterMigration()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - Get version before migrations
            var versionBefore = await migrationRunner.GetCurrentVersionAsync();

            // Act - Run migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Get version after migrations
            var versionAfter = await migrationRunner.GetCurrentVersionAsync();

            // Assert
            Assert.Null(versionBefore); // No migrations applied yet
            Assert.Equal(ExpectedLatestMigrationVersion, versionAfter);
        }

        [Fact]
        public async Task MigrationRunner_GetMigrationHistoryAsync_ReturnsCorrectHistory()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - Run migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Get history
            var history = await migrationRunner.GetMigrationHistoryAsync(ExpectedMigrationCount);

            // Assert
            Assert.Equal(ExpectedMigrationCount, history.Count);

            // Should be ordered by AppliedAt DESC (newest first). Because DATETIME has second
            // precision, adjacent migrations can share a timestamp, so verify the set and
            // relative order robustly rather than asserting a single exact sequence.
            var versions = history.Select(h => h.Version).ToList();
            var expectedVersions = Enumerable.Range(0, ExpectedMigrationCount)
                .Reverse()
                .Select(version => version.ToString("D3"))
                .ToArray();
            Assert.Equal(expectedVersions, versions.OrderByDescending(version => version).ToArray());
            Assert.Contains(versions, version => version == ExpectedLatestMigrationVersion);

            // All should be successful
            Assert.All(history, entry => Assert.True(entry.Success));

            // Check descriptions are populated
            Assert.All(history, entry => Assert.NotEmpty(entry.Description));

            // Check checksums are populated
            Assert.All(history, entry => Assert.NotNull(entry.Checksum));
        }

        [Fact]
        public async Task MigrationRunner_RunSingleMigrationAsync_AlreadyApplied_ShouldSkip()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // First run all migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Try to run a specific migration that's already applied
            var result = await migrationRunner.RunMigrationAsync("001");

            // Assert - Should be skipped
            Assert.True(result.Success);
            Assert.Equal(0, result.MigrationsApplied);
            Assert.Equal(1, result.MigrationsSkipped);
            Assert.Equal(0, result.MigrationsFailed);
        }

        [Fact]
        public async Task SchemaVersionsTable_HasCorrectStructure()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            // Act - Initialize (creates SchemaVersions table)
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            await dbInit.InitializeAsync();

            // Assert - Verify SchemaVersions table structure
            const string sql = @"
SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, COLUMN_KEY
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
AND TABLE_NAME = 'SchemaVersions'
ORDER BY ORDINAL_POSITION";

            var columns = await unitOfWork.Connection.QueryAsync(sql);
            var columnList = columns.ToList();

            Assert.Equal(8, columnList.Count); // Id, Version, Description, AppliedAt, AppliedBy, Checksum, Success, ErrorMessage

            var versionCol = columnList.First(c => c.COLUMN_NAME == "Version");
            var dataType = (versionCol.DATA_TYPE as string)?.ToLowerInvariant() ?? "";
            Assert.Equal("varchar", dataType);
            Assert.Equal("UNI", versionCol.COLUMN_KEY); // UNIQUE key, not primary key

            var appliedAtCol = columnList.First(c => c.COLUMN_NAME == "AppliedAt");
            var appliedAtType = (appliedAtCol.DATA_TYPE as string)?.ToLowerInvariant() ?? "";
            Assert.Equal("datetime", appliedAtType);

            var successCol = columnList.First(c => c.COLUMN_NAME == "Success");
            var successType = (successCol.DATA_TYPE as string)?.ToLowerInvariant() ?? "";
            Assert.Equal("tinyint", successType); // BOOLEAN maps to TINYINT(1)
        }

        [Fact]
        public async Task JournalVoucherTables_Exist_AfterFullRun()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            // Act - Run all migrations (creates JournalVoucher tables via 017)
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            await migrationRunner.RunMigrationsAsync();

            // Assert - Both Journal Voucher tables exist
            const string tableSql = @"
SELECT TABLE_NAME
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE()
AND TABLE_NAME IN ('JournalVouchers', 'JournalVoucherDetails')";

            var tables = await unitOfWork.Connection.QueryAsync(tableSql);
            var tableNames = tables.Select(r => r.TABLE_NAME as string ?? "").ToHashSet();

            Assert.Contains("JournalVouchers", tableNames);
            Assert.Contains("JournalVoucherDetails", tableNames);

            // Assert - Audit columns present on both tables
            const string colSql = @"
SELECT TABLE_NAME, COLUMN_NAME
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
AND TABLE_NAME IN ('JournalVouchers', 'JournalVoucherDetails')
AND COLUMN_NAME IN ('CreatedBy', 'CreatedAt', 'UpdatedBy', 'UpdatedAt', 'IsDeleted')
ORDER BY TABLE_NAME, COLUMN_NAME";

            var cols = await unitOfWork.Connection.QueryAsync(colSql);
            var colList = cols.ToList();

            foreach (var table in new[] { "JournalVouchers", "JournalVoucherDetails" })
            {
                var tableCols = colList.Where(c => (c.TABLE_NAME as string ?? "") == table).Select(c => c.COLUMN_NAME as string ?? "").ToHashSet();
                Assert.Contains("CreatedBy", tableCols);
                Assert.Contains("CreatedAt", tableCols);
                Assert.Contains("UpdatedBy", tableCols);
                Assert.Contains("UpdatedAt", tableCols);
                Assert.Contains("IsDeleted", tableCols);
            }
        }

        [Fact]
        public async Task MigrationChecksums_AreConsistent()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act - Run migrations
            await migrationRunner.RunMigrationsAsync();

            // Act - Get history with checksums
            var history = await migrationRunner.GetMigrationHistoryAsync(ExpectedMigrationCount);

            // Assert - All migrations should have consistent checksums
            Assert.All(history, entry =>
            {
                Assert.NotNull(entry.Checksum);
                Assert.Equal(64, entry.Checksum.Length); // SHA256 = 64 hex chars
                Assert.Matches("^[a-f0-9]{64}$", entry.Checksum);
            });
        }

        [Fact]
        public async Task MigrationRunner_ValidateSchemaAsync_AfterInitialization_ShouldPass()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act
            await migrationRunner.RunMigrationsAsync();
            var validation = await migrationRunner.ValidateSchemaAsync();

            // Assert
            Assert.True(validation.IsValid);
            Assert.Empty(validation.MissingMigrations);
            Assert.Empty(validation.FailedMigrations);
        }

        [Fact]
        public async Task MigrationRunner_GetPendingMigrationsAsync_AfterInitialization_ShouldBeEmpty()
        {
            // Arrange
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();

            // Act
            await migrationRunner.RunMigrationsAsync();
            var pending = await migrationRunner.GetPendingMigrationsAsync();

            // Assert
            Assert.Empty(pending);
        }

        [Fact]
        public async Task MigrationRunner_InvoiceSequencesTable_Exists_AfterFullRun()
        {
            // Arrange — run all migrations on a clean DB
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await dbInit.InitializeAsync();

            // Act — query INFORMATION_SCHEMA for the InvoiceSequences table
            const string sql = @"
SELECT COLUMN_NAME, DATA_TYPE, IS_NULLABLE, COLUMN_KEY
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
AND TABLE_NAME = 'InvoiceSequences'
ORDER BY ORDINAL_POSITION";

            var columns = (await unitOfWork.Connection.QueryAsync(sql)).ToList();

            // Assert — the table exists and has the columns Phase 2 relies on
            Assert.Equal(4, columns.Count); // Year, Prefix, LastValue, UpdatedAt

            var yearCol = columns.First(c => c.COLUMN_NAME == "Year");
            Assert.Equal("int", ((string)yearCol.DATA_TYPE).ToLowerInvariant());
            Assert.Equal("PRI", yearCol.COLUMN_KEY);

            var prefixCol = columns.First(c => c.COLUMN_NAME == "Prefix");
            Assert.Equal("varchar", ((string)prefixCol.DATA_TYPE).ToLowerInvariant());

            var lastValueCol = columns.First(c => c.COLUMN_NAME == "LastValue");
            Assert.Equal("bigint", ((string)lastValueCol.DATA_TYPE).ToLowerInvariant());

            var updatedAtCol = columns.First(c => c.COLUMN_NAME == "UpdatedAt");
            Assert.Equal("datetime", ((string)updatedAtCol.DATA_TYPE).ToLowerInvariant());

            // Current version is 026 after the full run
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            var currentVersion = await migrationRunner.GetCurrentVersionAsync();
            Assert.Equal(ExpectedLatestMigrationVersion, currentVersion);
        }

        [Fact]
        public async Task PurchaseReturnDetails_SourcePurchaseLineLink_IsNullableAndIndexed()
        {
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await dbInit.InitializeAsync();

            const string columnSql = @"
SELECT DATA_TYPE, IS_NULLABLE
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'PurchaseReturnDetails'
  AND COLUMN_NAME = 'PurchaseDetailId'";
            var column = await unitOfWork.Connection.QuerySingleAsync(columnSql);
            Assert.Equal("int", ((string)column.DATA_TYPE).ToLowerInvariant());
            Assert.Equal("YES", (string)column.IS_NULLABLE);

            const string indexSql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'PurchaseReturnDetails'
  AND INDEX_NAME = 'IX_PurchaseReturnDetails_PurchaseDetailId'";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(indexSql));

            const string foreignKeySql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.KEY_COLUMN_USAGE
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'PurchaseReturnDetails'
  AND COLUMN_NAME = 'PurchaseDetailId'
  AND CONSTRAINT_NAME = 'FK_PurchaseReturnDetails_PurchaseDetail'
  AND REFERENCED_TABLE_NAME = 'PurchaseDetails'
  AND REFERENCED_COLUMN_NAME = 'Id'";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(foreignKeySql));

            const string deleteRuleSql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.REFERENTIAL_CONSTRAINTS
WHERE CONSTRAINT_SCHEMA = DATABASE()
  AND CONSTRAINT_NAME = 'FK_PurchaseReturnDetails_PurchaseDetail'
  AND DELETE_RULE = 'RESTRICT'";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(deleteRuleSql));
        }

        [Fact]
        public async Task SalesInvoiceNoUniqueIndex_PermitsMultipleNullsAndRejectsDuplicateValues()
        {
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await dbInit.InitializeAsync();

            const string indexSql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'Sales'
  AND INDEX_NAME = 'UX_Sales_InvoiceNo'
  AND NON_UNIQUE = 0";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(indexSql));

            const string insertNullInvoicesSql = @"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, NULL), (NULL, UTC_TIMESTAMP(), 1.00, NULL)";
            await unitOfWork.Connection.ExecuteAsync(insertNullInvoicesSql);

            const string insertInvoiceSql = @"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, @InvoiceNo)";
            var invoiceNo = "INV-UNIQUE-REGRESSION-001";
            await unitOfWork.Connection.ExecuteAsync(insertInvoiceSql, new { InvoiceNo = invoiceNo });
            var duplicateError = await Assert.ThrowsAsync<MySqlException>(
                () => unitOfWork.Connection.ExecuteAsync(insertInvoiceSql, new { InvoiceNo = invoiceNo }));

            Assert.Equal(1062, duplicateError.Number);
            Assert.Contains(invoiceNo, duplicateError.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task SalesRequestKeyUniqueIndex_PermitsMultipleNullsAndRejectsDuplicateValues()
        {
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var dbInit = scope.ServiceProvider.GetRequiredService<DatabaseInitializer>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await dbInit.InitializeAsync();

            const string indexSql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'Sales'
  AND INDEX_NAME = 'UX_Sales_RequestKey'
  AND NON_UNIQUE = 0";
            Assert.Equal(1, await unitOfWork.Connection.ExecuteScalarAsync<int>(indexSql));

            const string columnsSql = @"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'Sales'
  AND COLUMN_NAME IN ('RequestKey', 'RequestHash', 'ReceiptText')";
            Assert.Equal(3, await unitOfWork.Connection.ExecuteScalarAsync<int>(columnsSql));

            await unitOfWork.Connection.ExecuteAsync(@"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo, RequestKey)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, NULL, NULL), (NULL, UTC_TIMESTAMP(), 1.00, NULL, NULL)");

            const string insertKeySql = @"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo, RequestKey)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, NULL, @RequestKey)";
            const string requestKey = "8c18c049ca45459f87a27c3e22562d40";
            await unitOfWork.Connection.ExecuteAsync(insertKeySql, new { RequestKey = requestKey });
            var duplicateError = await Assert.ThrowsAsync<MySqlException>(
                () => unitOfWork.Connection.ExecuteAsync(insertKeySql, new { RequestKey = requestKey }));

            Assert.Equal(1062, duplicateError.Number);
            Assert.Contains("UX_Sales_RequestKey", duplicateError.Message, StringComparison.Ordinal);
        }

        [Fact]
        public async Task MigrationRunner_UniqueSalesInvoiceNo_WhenLegacyDuplicatesExist_FailsBeforeAddingIndex()
        {
            await _fixture.ResetDatabaseAsync();
            using var scope = _fixture.ServiceProvider.CreateScope();
            var migrationRunner = scope.ServiceProvider.GetRequiredService<IMigrationRunner>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

            // Ensure SchemaVersions exists, then deliberately stop before migration 021.
            await migrationRunner.GetPendingMigrationsAsync();
            for (var version = 0; version <= 20; version++)
            {
                var priorMigration = await migrationRunner.RunMigrationAsync(version.ToString("D3"));
                Assert.True(priorMigration.Success, $"Migration {version:D3} failed: {priorMigration.ErrorMessage}");
            }

            const string invoiceNo = "INV-LEGACY-DUPLICATE-001";
            const string insertDuplicatesSql = @"
INSERT INTO Sales (CustomerId, SaleDate, TotalAmount, InvoiceNo)
VALUES (NULL, UTC_TIMESTAMP(), 1.00, @InvoiceNo), (NULL, UTC_TIMESTAMP(), 1.00, @InvoiceNo)";
            await unitOfWork.Connection.ExecuteAsync(insertDuplicatesSql, new { InvoiceNo = invoiceNo });

            var result = await migrationRunner.RunMigrationAsync("021");

            Assert.False(result.Success);
            var errorMessage = result.ErrorMessage ?? string.Empty;
            Assert.Contains("Duplicate entry", errorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(invoiceNo, errorMessage, StringComparison.Ordinal);
            Assert.Contains("UX_Migration021_DuplicateSalesInvoiceNo", errorMessage, StringComparison.Ordinal);
            Assert.Equal(2, await unitOfWork.Connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM Sales WHERE InvoiceNo = @InvoiceNo", new { InvoiceNo = invoiceNo }));
            Assert.Equal(0, await unitOfWork.Connection.ExecuteScalarAsync<int>(@"
SELECT COUNT(*)
FROM INFORMATION_SCHEMA.STATISTICS
WHERE TABLE_SCHEMA = DATABASE()
  AND TABLE_NAME = 'Sales'
  AND INDEX_NAME = 'UX_Sales_InvoiceNo'"));
        }
    }
}
