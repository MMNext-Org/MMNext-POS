using System;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Infrastructure;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Database restore helpers for operational recovery.
    /// </summary>
    public static class RestoreHelperService
    {
        private const string RestoreExecutionUnavailableMessage = "Direct SQL restore is disabled; restore only a validated MMNextPOS database backup archive.";

        /// <summary>
        /// Verifies the complete archive, table schemas, row payloads, and checksums before it is offered for restore.
        /// </summary>
        public static async Task<RestoreValidationResult> ValidateBackupFileAsync(
            string backupPath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = new RestoreValidationResult();
            if (string.IsNullOrWhiteSpace(backupPath))
            {
                result.ErrorMessage = "Backup path is null or empty.";
                return result;
            }

            if (!File.Exists(backupPath))
            {
                result.ErrorMessage = $"Backup file does not exist: {backupPath}";
                return result;
            }

            try
            {
                var validation = await MySqlDatabaseBackupProvider.ValidateBackupArchiveAsync(
                    backupPath,
                    cancellationToken).ConfigureAwait(false);
                result.IsValid = validation.IsValid;
                result.ErrorMessage = validation.ErrorMessage;
                result.FilePath = validation.IsValid ? validation.FilePath : null;
                result.FileSizeBytes = validation.FileSizeBytes;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                result.IsValid = false;
                result.ErrorMessage = $"Error validating backup file: {exception.Message}";
            }

            return result;
        }

        /// <summary>
        /// Reads the legacy database.sql entry when present. Current provider archives use a validated typed-data format.
        /// </summary>
        public static async Task<string?> ReadBackupSqlFromZipAsync(
            string zipPath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var archive = ZipFile.OpenRead(zipPath);
            var entry = archive.GetEntry("database.sql");
            if (entry == null)
            {
                return null;
            }

            await using var stream = entry.Open();
            using var reader = new StreamReader(stream);
            return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Arbitrary SQL imports remain disabled; restore only through the typed, checksum-verified provider.
        /// </summary>
        public static Task<RestoreResult> ExecuteSqlScriptAsync(
            string connectionString,
            string script,
            int? maxStatementsPerBatch = 10,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new RestoreResult
            {
                IsSuccess = false,
                Message = RestoreExecutionUnavailableMessage
            });
        }
    }

    /// <summary>
    /// Result of a restore operation.
    /// </summary>
    public class RestoreResult
    {
        public bool IsSuccess { get; set; }
        public string Message { get; set; } = string.Empty;
        public long DurationMs { get; set; }
        public int SuccessCount { get; set; }
        public int TotalStatements { get; set; }
    }

    /// <summary>
    /// Result of validating a database backup archive.
    /// </summary>
    public class RestoreValidationResult
    {
        public bool IsValid { get; set; }
        public string? ErrorMessage { get; set; }
        public string? FilePath { get; set; }
        public long FileSizeBytes { get; set; }
    }
}
