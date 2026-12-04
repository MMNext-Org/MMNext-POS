using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// Creates and restores local, verified logical database backups.
    /// </summary>
    public interface IDatabaseBackupProvider
    {
        Task<DatabaseBackupArtifact> CreateBackupAsync(
            string backupDirectory,
            string backupName,
            bool compress,
            CancellationToken cancellationToken = default);

        Task<DatabaseBackupValidationResult> ValidateBackupAsync(
            string archivePath,
            CancellationToken cancellationToken = default);

        Task<DatabaseRestoreReport> RestoreAsync(
            string archivePath,
            CancellationToken cancellationToken = default);
    }

    public sealed class DatabaseBackupArtifact
    {
        public string FilePath { get; init; } = string.Empty;
        public long FileSizeBytes { get; init; }
        public int TableCount { get; init; }
        public long RowCount { get; init; }
    }

    public sealed class DatabaseRestoreReport
    {
        public bool DataCommitted { get; init; }
        public int TableCount { get; init; }
        public long RowCount { get; init; }
        public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    }

    public sealed class DatabaseBackupValidationResult
    {
        public bool IsValid { get; init; }
        public string? ErrorMessage { get; init; }
        public string? FilePath { get; init; }
        public long FileSizeBytes { get; init; }
        public string? DatabaseName { get; init; }
        public int TableCount { get; init; }
        public long RowCount { get; init; }
    }
}
