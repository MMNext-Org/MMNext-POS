using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// Managed MySQL logical backup provider. It never invokes a shell or external dump utility.
    /// </summary>
    public sealed class MySqlDatabaseBackupProvider : IDatabaseBackupProvider
    {
        private const string TableListSql = @"
SELECT TABLE_NAME AS Name, TABLE_TYPE AS TableType, ENGINE AS Engine, AUTO_INCREMENT AS AutoIncrement
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE()
ORDER BY TABLE_NAME";

        private const string UnsupportedDatabaseObjectCountSql = @"
SELECT
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TRIGGERS WHERE TRIGGER_SCHEMA = DATABASE()) +
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.ROUTINES WHERE ROUTINE_SCHEMA = DATABASE()) +
    (SELECT COUNT(*) FROM INFORMATION_SCHEMA.EVENTS WHERE EVENT_SCHEMA = DATABASE())";

        private const string ColumnListSql = @"
SELECT COLUMN_NAME AS Name, EXTRA AS Extra
FROM INFORMATION_SCHEMA.COLUMNS
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @TableName
ORDER BY ORDINAL_POSITION";

        private static readonly byte[] NewLine = { (byte)'\n' };
        private readonly string _connectionString;

        public MySqlDatabaseBackupProvider(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("A database connection string is required.", nameof(connectionString));
            }

            var builder = new MySqlConnectionStringBuilder(connectionString);
            if (string.IsNullOrWhiteSpace(builder.Database))
            {
                throw new ArgumentException("The database connection string must name a database.", nameof(connectionString));
            }

            _connectionString = builder.ConnectionString;
        }

        public async Task<DatabaseBackupArtifact> CreateBackupAsync(
            string backupDirectory,
            string backupName,
            bool compress,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new ArgumentException("A local backup directory is required.", nameof(backupDirectory));
            }

            var directory = Path.GetFullPath(backupDirectory);
            Directory.CreateDirectory(directory);
            var prefix = GetBackupFileNamePrefix(backupName);
            var fileName = $"{prefix}{DateTime.UtcNow:yyyyMMdd_HHmmss_fff}_{Guid.NewGuid():N}.zip";
            var finalPath = Path.Combine(directory, fileName);
            var temporaryPath = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");

            try
            {
                var tableDescriptors = new List<BackupArchiveTable>();
                var manifest = new BackupArchiveManifest
                {
                    DatabaseName = string.Empty,
                    CreatedAtUtc = DateTime.UtcNow
                };

                await using (var connection = new MySqlConnection(_connectionString))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    var databaseName = await connection.QuerySingleAsync<string>(
                        new CommandDefinition("SELECT DATABASE()", cancellationToken: cancellationToken)).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(databaseName))
                    {
                        throw new InvalidOperationException("The connection is not scoped to a database.");
                    }

                    manifest.DatabaseName = databaseName;
                    await using var transaction = await connection.BeginTransactionAsync(
                        IsolationLevel.RepeatableRead,
                        cancellationToken).ConfigureAwait(false);

                    var databaseTables = (await connection.QueryAsync<DatabaseTableInfo>(
                        new CommandDefinition(TableListSql, transaction: transaction, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();
                    if (databaseTables.Count == 0)
                    {
                        throw new InvalidOperationException("The selected database contains no tables to back up.");
                    }

                    var unsupportedObjectCount = await connection.QuerySingleAsync<int>(new CommandDefinition(
                        UnsupportedDatabaseObjectCountSql,
                        transaction: transaction,
                        cancellationToken: cancellationToken)).ConfigureAwait(false);
                    if (unsupportedObjectCount > 0)
                    {
                        throw new NotSupportedException(
                            "The selected database contains triggers, routines, or scheduled events; the provider refuses to create an incomplete backup.");
                    }

                    var nonTables = databaseTables.Where(table => !string.Equals(table.TableType, "BASE TABLE", StringComparison.OrdinalIgnoreCase)).ToList();
                    if (nonTables.Count > 0)
                    {
                        throw new NotSupportedException("The selected database contains views or other objects; this provider currently backs up base tables only.");
                    }

                    var unsupportedEngines = databaseTables
                        .Where(table => !string.Equals(table.Engine, "InnoDB", StringComparison.OrdinalIgnoreCase))
                        .ToList();
                    if (unsupportedEngines.Count > 0)
                    {
                        throw new NotSupportedException("A consistent transactional backup requires every table to use InnoDB.");
                    }

                    await using (var fileStream = new FileStream(
                        temporaryPath,
                        FileMode.CreateNew,
                        FileAccess.ReadWrite,
                        FileShare.None,
                        bufferSize: 81920,
                        FileOptions.Asynchronous | FileOptions.SequentialScan))
                    {
                        var compressionLevel = compress ? CompressionLevel.Optimal : CompressionLevel.NoCompression;
                        using (var archive = new ZipArchive(fileStream, ZipArchiveMode.Create, leaveOpen: true))
                        {
                            for (var index = 0; index < databaseTables.Count; index++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                var table = databaseTables[index];
                                var createSql = await ReadCreateTableSqlAsync(connection, transaction, table.Name, cancellationToken).ConfigureAwait(false);
                                var columns = (await connection.QueryAsync<DatabaseColumnInfo>(
                                    new CommandDefinition(
                                        ColumnListSql,
                                        new { TableName = table.Name },
                                        transaction,
                                        cancellationToken: cancellationToken)).ConfigureAwait(false))
                                    .Where(column => !IsGeneratedColumn(column.Extra))
                                    .Select(column => new BackupColumnSchema { Name = column.Name })
                                    .ToList();

                                if (columns.Count == 0)
                                {
                                    throw new InvalidOperationException($"Table '{table.Name}' has no restorable columns.");
                                }

                                var schema = new BackupTableSchema
                                {
                                    Name = table.Name,
                                    Engine = table.Engine,
                                    CreateSql = createSql,
                                    Columns = columns
                                };
                                if (!DatabaseBackupArchive.IsSafeCreateTableStatement(schema.Name, schema.CreateSql))
                                {
                                    throw new InvalidDataException($"The database returned an unsupported table definition for '{table.Name}'.");
                                }

                                var schemaBytes = JsonSerializer.SerializeToUtf8Bytes(schema, DatabaseBackupArchive.JsonOptions);
                                var schemaEntryName = DatabaseBackupArchive.GetSchemaEntryName(index);
                                var schemaEntry = archive.CreateEntry(schemaEntryName, compressionLevel);
                                await using (var schemaStream = schemaEntry.Open())
                                {
                                    await schemaStream.WriteAsync(schemaBytes.AsMemory(), cancellationToken).ConfigureAwait(false);
                                }

                                var dataEntryName = DatabaseBackupArchive.GetDataEntryName(index);
                                var dataEntry = archive.CreateEntry(dataEntryName, compressionLevel);
                                var dataHash = await WriteTableRowsAsync(
                                    archive,
                                    dataEntry,
                                    connection,
                                    transaction,
                                    schema,
                                    cancellationToken).ConfigureAwait(false);

                                tableDescriptors.Add(new BackupArchiveTable
                                {
                                    Name = table.Name,
                                    AutoIncrement = table.AutoIncrement,
                                    SchemaEntry = schemaEntryName,
                                    SchemaSha256 = Convert.ToHexString(SHA256.HashData(schemaBytes)),
                                    DataEntry = dataEntryName,
                                    DataSha256 = dataHash.Hash,
                                    RowCount = dataHash.RowCount
                                });
                            }

                            manifest.TableCount = tableDescriptors.Count;
                            manifest.Tables = tableDescriptors;
                            var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(manifest, DatabaseBackupArchive.JsonOptions);
                            var manifestEntry = archive.CreateEntry(DatabaseBackupArchive.ManifestEntryName, compressionLevel);
                            await using var manifestStream = manifestEntry.Open();
                            await manifestStream.WriteAsync(manifestBytes.AsMemory(), cancellationToken).ConfigureAwait(false);
                        }

                        await fileStream.FlushAsync(cancellationToken).ConfigureAwait(false);
                        fileStream.Flush(flushToDisk: true);
                    }

                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                }

                var validation = await ValidateBackupArchiveAsync(temporaryPath, cancellationToken).ConfigureAwait(false);
                if (!validation.IsValid)
                {
                    throw new InvalidDataException(validation.ErrorMessage ?? "The generated backup failed validation.");
                }

                File.Move(temporaryPath, finalPath);
                var fileInfo = new FileInfo(finalPath);
                return new DatabaseBackupArtifact
                {
                    FilePath = finalPath,
                    FileSizeBytes = fileInfo.Length,
                    TableCount = validation.TableCount,
                    RowCount = validation.RowCount
                };
            }
            catch
            {
                TryDelete(temporaryPath);
                throw;
            }
        }

        public Task<DatabaseBackupValidationResult> ValidateBackupAsync(
            string archivePath,
            CancellationToken cancellationToken = default)
        {
            return ValidateBackupArchiveAsync(archivePath, cancellationToken);
        }

        public async Task<DatabaseRestoreReport> RestoreAsync(
            string archivePath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(archivePath))
            {
                throw new ArgumentException("A backup archive path is required.", nameof(archivePath));
            }

            var fullPath = Path.GetFullPath(archivePath);
            var fileInfo = new FileInfo(fullPath);
            if (!fileInfo.Exists || fileInfo.Length == 0)
            {
                throw new FileNotFoundException("Backup archive does not exist or is empty.", fullPath);
            }

            await using var fileStream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            using var archive = new ZipArchive(fileStream, ZipArchiveMode.Read, leaveOpen: true);
            var validation = await DatabaseBackupArchive.ValidateArchiveAsync(
                archive,
                fullPath,
                fileInfo.Length,
                cancellationToken).ConfigureAwait(false);
            if (!validation.IsValid)
            {
                throw new InvalidDataException(validation.ErrorMessage ?? "Backup archive validation failed.");
            }

            var manifest = await DatabaseBackupArchive.ReadManifestAsync(archive, cancellationToken).ConfigureAwait(false);
            var schemas = new List<BackupTableSchema>(manifest.Tables.Count);
            foreach (var table in manifest.Tables)
            {
                schemas.Add(await DatabaseBackupArchive.ReadTableSchemaAsync(archive, table, cancellationToken).ConfigureAwait(false));
            }

            await using var connection = new MySqlConnection(_connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var targetDatabase = await connection.QuerySingleAsync<string>(
                new CommandDefinition("SELECT DATABASE()", cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (!string.Equals(targetDatabase, manifest.DatabaseName, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"Backup database '{manifest.DatabaseName}' does not match the configured target database.");
            }

            var unsupportedTargetObjectCount = await connection.QuerySingleAsync<int>(
                new CommandDefinition(UnsupportedDatabaseObjectCountSql, cancellationToken: cancellationToken)).ConfigureAwait(false);
            if (unsupportedTargetObjectCount > 0)
            {
                throw new NotSupportedException(
                    "The target database contains triggers, routines, or scheduled events that this provider cannot safely restore.");
            }

            var targetObjects = (await connection.QueryAsync<DatabaseTableInfo>(
                new CommandDefinition(TableListSql, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToList();
            if (targetObjects.Any(table => !string.Equals(table.TableType, "BASE TABLE", StringComparison.OrdinalIgnoreCase)))
            {
                throw new NotSupportedException("The target database contains views or other objects that this provider cannot safely restore.");
            }

            if (targetObjects.Any(table => !string.Equals(table.Engine, "InnoDB", StringComparison.OrdinalIgnoreCase)))
            {
                throw new NotSupportedException("The target database contains a non-InnoDB table and cannot be restored transactionally.");
            }

            var schemasByName = schemas.ToDictionary(schema => schema.Name, StringComparer.OrdinalIgnoreCase);
            var targetNames = targetObjects.Select(table => table.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var extraTables = targetNames.Where(name => !schemasByName.ContainsKey(name)).ToList();
            if (extraTables.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Restore was refused because the target has extra tables not present in the backup: {string.Join(", ", extraTables)}.");
            }

            foreach (var targetTable in targetObjects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var expectedSchema = schemasByName[targetTable.Name];
                var actualCreateSql = await ReadCreateTableSqlAsync(connection, transaction: null, targetTable.Name, cancellationToken).ConfigureAwait(false);
                if (!string.Equals(
                    DatabaseBackupArchive.NormalizeCreateTableStatement(actualCreateSql),
                    DatabaseBackupArchive.NormalizeCreateTableStatement(expectedSchema.CreateSql),
                    StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"Restore was refused because the schema for target table '{targetTable.Name}' does not match the backup.");
                }
            }

            var missingSchemas = schemas.Where(schema => !targetNames.Contains(schema.Name)).ToList();
            long restoredRows = 0;
            var createdTables = new List<string>();
            var restoreState = new RestoreAttemptState();
            Exception? restoreException = null;
            Exception? createdTableCleanupException = null;
            Exception? foreignKeyChecksRestoreException = null;
            try
            {
                if (missingSchemas.Count > 0)
                {
                    await restoreState.DisableForeignKeyChecksAsync(
                        token => SetForeignKeyChecksAsync(connection, enabled: false, token),
                        cancellationToken).ConfigureAwait(false);

                    foreach (var schema in missingSchemas)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!DatabaseBackupArchive.IsSafeCreateTableStatement(schema.Name, schema.CreateSql) ||
                            !string.Equals(schema.Engine, "InnoDB", StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException($"The backup has an unsafe or unsupported table definition for '{schema.Name}'.");
                        }

                        await CreateTableAndTrackAsync(
                            schema.Name,
                            async token =>
                            {
                                await using var createCommand = new MySqlCommand(schema.CreateSql, connection)
                                {
                                    CommandTimeout = 0
                                };
                                await createCommand.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                            },
                            token => TableExistsAsync(connection, schema.Name, token),
                            createdTables.Add,
                            cancellationToken).ConfigureAwait(false);
                    }
                }

                if (!restoreState.ForeignKeyChecksMayBeDisabled)
                {
                    await restoreState.DisableForeignKeyChecksAsync(
                        token => SetForeignKeyChecksAsync(connection, enabled: false, token),
                        cancellationToken).ConfigureAwait(false);
                }

                await using var transaction = await connection.BeginTransactionAsync(
                    IsolationLevel.ReadCommitted,
                    cancellationToken).ConfigureAwait(false);

                try
                {
                    foreach (var schema in schemas)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await using var deleteCommand = new MySqlCommand(
                            $"DELETE FROM {DatabaseBackupArchive.QuoteIdentifier(schema.Name)}",
                            connection,
                            transaction)
                        {
                            CommandTimeout = 0
                        };
                        await deleteCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    for (var index = 0; index < manifest.Tables.Count; index++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var table = manifest.Tables[index];
                        var schema = schemas[index];
                        var columns = schema.Columns;
                        var quotedColumns = string.Join(", ", columns.Select(column => DatabaseBackupArchive.QuoteIdentifier(column.Name)));
                        var parameterNames = string.Join(", ", columns.Select((_, columnIndex) => $"@p{columnIndex}"));
                        await using var insertCommand = new MySqlCommand(
                            $"INSERT INTO {DatabaseBackupArchive.QuoteIdentifier(schema.Name)} ({quotedColumns}) VALUES ({parameterNames})",
                            connection,
                            transaction)
                        {
                            CommandTimeout = 0
                        };

                        for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
                        {
                            insertCommand.Parameters.Add(new MySqlParameter($"p{columnIndex}", DBNull.Value));
                        }

                        var dataEntry = archive.GetEntry(table.DataEntry)
                            ?? throw new InvalidDataException($"Missing data for table '{table.Name}'.");
                        await foreach (var row in DatabaseBackupArchive.ReadRowsAsync(
                            dataEntry,
                            columns.Count,
                            cancellationToken).ConfigureAwait(false))
                        {
                            for (var columnIndex = 0; columnIndex < columns.Count; columnIndex++)
                            {
                                insertCommand.Parameters[columnIndex].Value = DatabaseBackupArchive.DeserializeCell(row[columnIndex]) ?? DBNull.Value;
                            }

                            await insertCommand.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                            restoredRows = checked(restoredRows + 1);
                        }
                    }

                    await restoreState.CommitAsync(
                        token => transaction.CommitAsync(token),
                        cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Preserve the original restore error; transaction disposal is a final rollback safeguard.
                    }
                    throw;
                }
            }
            catch (Exception exception)
            {
                restoreException = exception;
                if (createdTables.Count > 0 && restoreState.CanRemoveCreatedTables)
                {
                    try
                    {
                        if (!restoreState.ForeignKeyChecksMayBeDisabled)
                        {
                            await restoreState.DisableForeignKeyChecksAsync(
                                token => SetForeignKeyChecksAsync(connection, enabled: false, token),
                                CancellationToken.None).ConfigureAwait(false);
                        }

                        foreach (var tableName in createdTables.AsEnumerable().Reverse())
                        {
                            await using var dropCommand = new MySqlCommand(
                                $"DROP TABLE IF EXISTS {DatabaseBackupArchive.QuoteIdentifier(tableName)}",
                                connection)
                            {
                                CommandTimeout = 0
                            };
                            await dropCommand.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                        }
                    }
                    catch (Exception cleanupException)
                    {
                        createdTableCleanupException = new InvalidOperationException(
                            "One or more tables created during the restore could not be removed.",
                            cleanupException);
                    }
                }
            }

            if (restoreState.ForeignKeyChecksMayBeDisabled)
            {
                try
                {
                    await SetForeignKeyChecksAsync(connection, enabled: true, CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    foreignKeyChecksRestoreException = exception;
                }
            }

            var autoIncrementCounters = manifest.Tables
                .Where(table => table.AutoIncrement.HasValue && table.AutoIncrement.Value > 0)
                .Select(table => (table.Name, table.AutoIncrement!.Value));
            return await CompleteRestoreAsync(
                restoreState,
                restoreException,
                createdTableCleanupException,
                foreignKeyChecksRestoreException,
                manifest.TableCount,
                restoredRows,
                autoIncrementCounters,
                async (tableName, autoIncrement) =>
                {
                    await using var autoIncrementCommand = new MySqlCommand(
                        $"ALTER TABLE {DatabaseBackupArchive.QuoteIdentifier(tableName)} AUTO_INCREMENT = {autoIncrement.ToString(CultureInfo.InvariantCulture)}",
                        connection)
                    {
                        CommandTimeout = 0
                    };
                    await autoIncrementCommand.ExecuteNonQueryAsync(CancellationToken.None).ConfigureAwait(false);
                }).ConfigureAwait(false);
        }

        public static string GetBackupFileNamePrefix(string backupName)
        {
            var originalName = backupName ?? string.Empty;
            var safeName = GetSafeBackupName(originalName);
            var nameHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(originalName)));
            return $"MMNextPOS_Backup_{safeName}_{nameHash}_";
        }

        public static string GetLegacyBackupFileNamePrefix(string backupName)
        {
            return $"MMNextPOS_Backup_{GetSafeBackupName(backupName)}_";
        }

        private static string GetSafeBackupName(string? backupName)
        {
            var invalidWindowsCharacters = "<>:\"/\\|?*";
            var safeName = new string((backupName ?? string.Empty)
                .Select(character => char.IsControl(character) || invalidWindowsCharacters.Contains(character) || Path.GetInvalidFileNameChars().Contains(character)
                    ? '_'
                    : character)
                .ToArray())
                .Trim()
                .Trim('.');
            if (string.IsNullOrWhiteSpace(safeName))
            {
                safeName = "Database";
            }
            return safeName;
        }

        public static Task<DatabaseBackupValidationResult> ValidateBackupArchiveAsync(
            string archivePath,
            CancellationToken cancellationToken = default)
        {
            return DatabaseBackupArchive.ValidateAsync(archivePath, cancellationToken);
        }

        internal static Exception? CombineRestoreFailures(params Exception?[] failures)
        {
            var exceptions = failures.Where(failure => failure is not null).Select(failure => failure!).ToList();
            return exceptions.Count switch
            {
                0 => null,
                1 => exceptions[0],
                _ => new AggregateException(
                    "Restore failed and one or more cleanup steps also failed.",
                    exceptions)
            };
        }

        internal static Exception? CombineRestoreFailures(
            RestoreAttemptState restoreState,
            Exception? restoreException,
            Exception? createdTableCleanupException,
            Exception? foreignKeyChecksRestoreException)
        {
            return CombineRestoreFailures(
                restoreException,
                createdTableCleanupException,
                restoreState.DataTransactionCommitted ? null : foreignKeyChecksRestoreException);
        }

        internal static async Task<DatabaseRestoreReport> CompleteRestoreAsync(
            RestoreAttemptState restoreState,
            Exception? restoreException,
            Exception? createdTableCleanupException,
            Exception? foreignKeyChecksRestoreException,
            int tableCount,
            long rowCount,
            IEnumerable<(string TableName, ulong AutoIncrement)> autoIncrementCounters,
            Func<string, ulong, Task> restoreAutoIncrement)
        {
            var restoreFailure = CombineRestoreFailures(
                restoreState,
                restoreState.DataTransactionCommitted ? null : restoreException,
                createdTableCleanupException,
                foreignKeyChecksRestoreException);
            if (restoreFailure != null)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(restoreFailure).Throw();
            }

            return await CreateCommittedRestoreReportAsync(
                restoreState,
                tableCount,
                rowCount,
                autoIncrementCounters,
                restoreAutoIncrement,
                foreignKeyChecksRestoreException: restoreState.DataTransactionCommitted
                    ? foreignKeyChecksRestoreException
                    : null,
                postCommitRestoreException: restoreState.DataTransactionCommitted
                    ? restoreException
                    : null).ConfigureAwait(false);
        }

        internal static async Task<DatabaseRestoreReport> CreateCommittedRestoreReportAsync(
            RestoreAttemptState restoreState,
            int tableCount,
            long rowCount,
            IEnumerable<(string TableName, ulong AutoIncrement)> autoIncrementCounters,
            Func<string, ulong, Task> restoreAutoIncrement,
            Exception? foreignKeyChecksRestoreException = null,
            Exception? postCommitRestoreException = null)
        {
            if (!restoreState.DataTransactionCommitted)
            {
                throw new InvalidOperationException("A committed restore report cannot be created before the data transaction commits.");
            }

            var warnings = new List<string>();
            if (postCommitRestoreException != null)
            {
                warnings.Add(
                    $"Data restore was committed, but a post-commit restore step failed: {postCommitRestoreException.Message}");
            }

            if (foreignKeyChecksRestoreException != null)
            {
                warnings.Add(
                    $"Data restore was committed, but FOREIGN_KEY_CHECKS could not be re-enabled: {foreignKeyChecksRestoreException.Message}");
            }

            foreach (var (tableName, autoIncrement) in autoIncrementCounters)
            {
                try
                {
                    await restoreAutoIncrement(tableName, autoIncrement).ConfigureAwait(false);
                }
                catch (Exception exception)
                {
                    warnings.Add(
                        $"Data restore was committed, but AUTO_INCREMENT for table '{tableName}' could not be restored: {exception.Message}");
                }
            }

            return new DatabaseRestoreReport
            {
                DataCommitted = restoreState.DataTransactionCommitted,
                TableCount = tableCount,
                RowCount = rowCount,
                Warnings = warnings
            };
        }

        internal static async Task CreateTableAndTrackAsync(
            string tableName,
            Func<CancellationToken, Task> createTable,
            Func<CancellationToken, Task<bool>> tableExists,
            Action<string> recordCreatedTable,
            CancellationToken cancellationToken)
        {
            try
            {
                await createTable(cancellationToken).ConfigureAwait(false);
            }
            catch (Exception createException)
            {
                bool objectExists;
                try
                {
                    objectExists = await tableExists(CancellationToken.None).ConfigureAwait(false);
                }
                catch (Exception inspectionException)
                {
                    throw new InvalidOperationException(
                        $"CREATE TABLE for '{tableName}' failed and its outcome could not be verified. The table may remain; ownership cannot be confirmed, so it was not added to restore cleanup and will not be dropped. Restore stopped; inspect whether the table exists before retrying.",
                        new AggregateException(createException, inspectionException));
                }

                if (objectExists)
                {
                    throw new InvalidOperationException(
                        $"CREATE TABLE for '{tableName}' failed, but an object with that name now exists. Ownership cannot be confirmed, so it was not added to restore cleanup and will not be dropped. Restore stopped; inspect the table before retrying.",
                        createException);
                }

                throw;
            }

            // An acknowledged CREATE TABLE is the only case in which this restore claims ownership for cleanup.
            recordCreatedTable(tableName);
        }

        private static async Task<bool> TableExistsAsync(
            MySqlConnection connection,
            string tableName,
            CancellationToken cancellationToken)
        {
            var count = await connection.QuerySingleAsync<int>(new CommandDefinition(
                @"SELECT COUNT(*)
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = @TableName",
                new { TableName = tableName },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return count > 0;
        }

        internal sealed class RestoreAttemptState
        {
            internal bool ForeignKeyChecksMayBeDisabled { get; private set; }
            internal bool CommitStarted { get; private set; }
            internal bool DataTransactionCommitted { get; private set; }
            internal bool CanRemoveCreatedTables => !CommitStarted;

            internal async Task DisableForeignKeyChecksAsync(
                Func<CancellationToken, Task> disable,
                CancellationToken cancellationToken)
            {
                ForeignKeyChecksMayBeDisabled = true;
                await disable(cancellationToken).ConfigureAwait(false);
            }

            internal async Task CommitAsync(
                Func<CancellationToken, Task> commit,
                CancellationToken cancellationToken)
            {
                CommitStarted = true;
                await commit(cancellationToken).ConfigureAwait(false);
                DataTransactionCommitted = true;
            }
        }

        private static async Task<(string Hash, long RowCount)> WriteTableRowsAsync(
            ZipArchive archive,
            ZipArchiveEntry dataEntry,
            MySqlConnection connection,
            MySqlTransaction transaction,
            BackupTableSchema schema,
            CancellationToken cancellationToken)
        {
            var columnList = string.Join(", ", schema.Columns.Select(column => DatabaseBackupArchive.QuoteIdentifier(column.Name)));
            var sql = $"SELECT {columnList} FROM {DatabaseBackupArchive.QuoteIdentifier(schema.Name)}";
            await using var command = new MySqlCommand(sql, connection, transaction)
            {
                CommandTimeout = 0
            };
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            await using var entryStream = dataEntry.Open();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long rowCount = 0;

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var row = new BackupCell[reader.FieldCount];
                for (var index = 0; index < reader.FieldCount; index++)
                {
                    row[index] = DatabaseBackupArchive.ToBackupCell(reader.IsDBNull(index) ? null : reader.GetValue(index));
                }

                var bytes = JsonSerializer.SerializeToUtf8Bytes(row, DatabaseBackupArchive.JsonOptions);
                hash.AppendData(bytes);
                hash.AppendData(NewLine);
                await entryStream.WriteAsync(bytes.AsMemory(), cancellationToken).ConfigureAwait(false);
                await entryStream.WriteAsync(NewLine.AsMemory(), cancellationToken).ConfigureAwait(false);
                rowCount = checked(rowCount + 1);
            }

            return (Convert.ToHexString(hash.GetHashAndReset()), rowCount);
        }

        private static async Task<string> ReadCreateTableSqlAsync(
            MySqlConnection connection,
            MySqlTransaction? transaction,
            string tableName,
            CancellationToken cancellationToken)
        {
            await using var command = new MySqlCommand(
                $"SHOW CREATE TABLE {DatabaseBackupArchive.QuoteIdentifier(tableName)}",
                connection,
                transaction)
            {
                CommandTimeout = 0
            };
            await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                throw new InvalidOperationException($"MySQL did not return a definition for table '{tableName}'.");
            }
            return reader.GetString(1);
        }

        private static bool IsGeneratedColumn(string? extra)
        {
            return extra?.Contains("VIRTUAL GENERATED", StringComparison.OrdinalIgnoreCase) == true ||
                   extra?.Contains("STORED GENERATED", StringComparison.OrdinalIgnoreCase) == true;
        }

        private static async Task SetForeignKeyChecksAsync(
            MySqlConnection connection,
            bool enabled,
            CancellationToken cancellationToken)
        {
            await SetForeignKeyChecksAsync(connection, transaction: null, enabled, cancellationToken).ConfigureAwait(false);
        }

        private static async Task SetForeignKeyChecksAsync(
            MySqlConnection connection,
            MySqlTransaction? transaction,
            bool enabled,
            CancellationToken cancellationToken)
        {
            await using var command = new MySqlCommand(
                enabled ? "SET FOREIGN_KEY_CHECKS = 1" : "SET FOREIGN_KEY_CHECKS = 0",
                connection,
                transaction)
            {
                CommandTimeout = 0
            };
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // The original backup failure is more useful than a temporary-file cleanup error.
            }
        }

        private sealed class DatabaseTableInfo
        {
            public string Name { get; set; } = string.Empty;
            public string TableType { get; set; } = string.Empty;
            public string? Engine { get; set; }
            public ulong? AutoIncrement { get; set; }
        }

        private sealed class DatabaseColumnInfo
        {
            public string Name { get; set; } = string.Empty;
            public string? Extra { get; set; }
        }
    }
}
