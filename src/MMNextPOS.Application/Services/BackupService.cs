using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class BackupService : IBackupService
    {
        private const int MaximumStatusMessageLength = 1000;
        private readonly IBackupSettingRepository _repo;
        private readonly IAuditService _auditService;
        private readonly IDatabaseBackupProvider _backupProvider;

        public BackupService(
            IBackupSettingRepository repo,
            IAuditService auditService,
            IDatabaseBackupProvider backupProvider)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _auditService = auditService ?? throw new ArgumentNullException(nameof(auditService));
            _backupProvider = backupProvider ?? throw new ArgumentNullException(nameof(backupProvider));
        }

        public async Task<BackupSetting?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            return await _repo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        }

        public async Task<BackupSetting?> GetByNameAsync(string name, CancellationToken cancellationToken = default)
        {
            return await _repo.GetByNameAsync(name, cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<BackupSetting>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            return await _repo.GetAllAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<BackupSetting>> GetActiveBackupsAsync(CancellationToken cancellationToken = default)
        {
            return await _repo.GetActiveBackupsAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<BackupSetting> AddAsync(BackupSetting setting, CancellationToken cancellationToken = default)
        {
            var result = await _repo.AddAsync(setting, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(BackupSetting), result.Id, "Create", null, result, 1, "System", $"Created backup setting {result.Name}", cancellationToken).ConfigureAwait(false);
            return result;
        }

        public async Task UpdateAsync(BackupSetting setting, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(setting.Id, cancellationToken).ConfigureAwait(false);
            await _repo.UpdateAsync(setting, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(BackupSetting), setting.Id, "Update", existing, setting, 1, "System", $"Updated backup setting {setting.Name}", cancellationToken).ConfigureAwait(false);
        }

        public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            var existing = await _repo.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
            await _repo.DeleteAsync(id, cancellationToken).ConfigureAwait(false);
            await _auditService.LogAsync(nameof(BackupSetting), id, "Delete", existing, null, 1, "System", $"Deleted backup setting {existing?.Name ?? id.ToString()}", cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> RunBackupAsync(int backupSettingId, CancellationToken cancellationToken = default)
        {
            var setting = await _repo.GetByIdAsync(backupSettingId, cancellationToken).ConfigureAwait(false);
            if (setting == null)
            {
                return false;
            }

            cancellationToken.ThrowIfCancellationRequested();
            var result = new BackupResult
            {
                BackupSettingId = setting.Id,
                StartedAt = DateTime.UtcNow,
                Status = "Running"
            };

            try
            {
                ValidateDatabaseOnlySetting(setting);
                var backupDirectory = ResolveBackupDirectory(setting.BackupPath);
                var legacyBackupDirectory = ResolveLegacyBackupDirectory(setting.BackupPath);
                var artifact = await _backupProvider.CreateBackupAsync(
                    backupDirectory,
                    setting.Name,
                    setting.CompressBackup,
                    cancellationToken).ConfigureAwait(false);
                var retentionWarning = PruneExpiredArchives(
                    backupDirectory,
                    legacyBackupDirectory,
                    setting.Name,
                    setting.RetentionDays,
                    artifact.FilePath);

                result.CompletedAt = DateTime.UtcNow;
                result.Status = retentionWarning == null ? "Success" : "SuccessWithWarnings";
                result.FilePath = artifact.FilePath;
                result.BackupSizeBytes = artifact.FileSizeBytes;
                result.ErrorMessage = retentionWarning ?? string.Empty;
                setting.LastRunAt = result.StartedAt;
                setting.NextRunAt = CalculateNextRun(setting, DateTime.Now);
                setting.LastStatus = result.Status;
                setting.LastErrorMessage = result.ErrorMessage;
                await _repo.UpdateAsync(setting, cancellationToken).ConfigureAwait(false);
                await _auditService.LogAsync(
                    nameof(BackupSetting), setting.Id, "Backup", null, result, 1, "System",
                    $"Database backup completed: {artifact.FilePath}" +
                    (retentionWarning == null ? string.Empty : $" Warning: {retentionWarning}"),
                    cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                result.CompletedAt = DateTime.UtcNow;
                result.Status = "Failed";
                result.ErrorMessage = LimitStatusMessage(exception.Message);
                setting.LastStatus = result.Status;
                setting.LastErrorMessage = result.ErrorMessage;
                await _repo.UpdateAsync(setting, cancellationToken).ConfigureAwait(false);
                await _auditService.LogAsync(
                    nameof(BackupSetting), setting.Id, "Backup", null, result, 1, "System",
                    $"Database backup failed: {result.ErrorMessage}", cancellationToken).ConfigureAwait(false);
                return false;
            }
        }

        public async Task<IReadOnlyList<BackupResult>> GetBackupHistoryAsync(
            int backupSettingId,
            int limit = 50,
            CancellationToken cancellationToken = default)
        {
            return await _repo.GetBackupHistoryAsync(backupSettingId, limit, cancellationToken).ConfigureAwait(false);
        }

        public async Task<BackupRestoreResult> RestoreAsync(
            int backupSettingId,
            DateTime? restorePoint = null,
            CancellationToken cancellationToken = default)
        {
            var setting = await _repo.GetByIdAsync(backupSettingId, cancellationToken).ConfigureAwait(false);
            if (setting == null)
            {
                return new BackupRestoreResult { ErrorMessage = "The backup setting was not found." };
            }

            cancellationToken.ThrowIfCancellationRequested();
            var result = new BackupResult
            {
                BackupSettingId = setting.Id,
                StartedAt = DateTime.UtcNow,
                Status = "Running"
            };
            DatabaseRestoreReport? restoreReport = null;
            string? backupPath = null;
            var skippedArchiveWarnings = new List<string>();

            try
            {
                ValidateDatabaseOnlySetting(setting);
                var backupDirectory = ResolveBackupDirectory(setting.BackupPath);
                var legacyBackupDirectory = ResolveLegacyBackupDirectory(setting.BackupPath);
                var pathComparer = OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal;
                var backupCandidates = FindRestoreArchives(
                        backupDirectory,
                        setting.Name,
                        restorePoint,
                        includeCurrentFormat: true)
                    .Concat(string.Equals(
                            Path.GetFullPath(backupDirectory),
                            Path.GetFullPath(legacyBackupDirectory),
                            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)
                        ? Array.Empty<string>()
                        : FindRestoreArchives(
                            legacyBackupDirectory,
                            setting.Name,
                            restorePoint,
                            includeCurrentFormat: false))
                    .Distinct(pathComparer)
                    .OrderByDescending(path => new FileInfo(path).LastWriteTimeUtc)
                    .ToList();
                if (backupCandidates.Count == 0)
                {
                    var missingBackupMessage = IsLegacyNamePathSafe(setting.Name)
                        ? "No valid local database backup was found for this setting."
                        : "No valid local database backup was found. Legacy archive lookup was refused because the setting name contains unsafe path components.";
                    throw new FileNotFoundException(missingBackupMessage);
                }

                foreach (var candidatePath in backupCandidates)
                {
                    if (IsReparsePointArchive(candidatePath))
                    {
                        skippedArchiveWarnings.Add(
                            $"Skipped backup archive '{Path.GetFileName(candidatePath)}' because it disappeared or became a reparse point before validation.");
                        continue;
                    }

                    var validation = await _backupProvider.ValidateBackupAsync(candidatePath, cancellationToken).ConfigureAwait(false);
                    if (IsReparsePointArchive(candidatePath))
                    {
                        skippedArchiveWarnings.Add(
                            $"Skipped backup archive '{Path.GetFileName(candidatePath)}' because it became a reparse point during validation.");
                        continue;
                    }

                    if (validation.IsValid)
                    {
                        backupPath = candidatePath;
                        break;
                    }

                    var reason = string.IsNullOrWhiteSpace(validation.ErrorMessage)
                        ? "archive validation failed"
                        : validation.ErrorMessage;
                    skippedArchiveWarnings.Add(
                        $"Skipped invalid backup archive '{Path.GetFileName(candidatePath)}': {reason}");
                }

                if (backupPath == null)
                {
                    throw new InvalidDataException(
                        $"No valid local database backup was found for this setting. {string.Join(" ", skippedArchiveWarnings)}");
                }

                // These checks are best-effort: validation and restore open archives by path, not a pinned handle.
                // Protect the configured roots, their ancestors, and legacy nested directories from untrusted writes/renames until restore completes.
                if (IsReparsePointArchive(backupPath))
                {
                    throw new InvalidDataException("The selected backup archive became a reparse point before restore.");
                }

                restoreReport = await _backupProvider.RestoreAsync(backupPath, cancellationToken).ConfigureAwait(false);
                if (!restoreReport.DataCommitted)
                {
                    throw new InvalidOperationException("The database provider did not confirm that the restore data transaction committed.");
                }

                var restoreWarnings = restoreReport.Warnings.Concat(skippedArchiveWarnings).ToList();
                result.CompletedAt = DateTime.UtcNow;
                result.Status = restoreWarnings.Count > 0 ? "SuccessWithWarnings" : "Success";
                result.FilePath = backupPath;
                result.BackupSizeBytes = new FileInfo(backupPath).Length;
                result.ErrorMessage = restoreWarnings.Count > 0
                    ? LimitStatusMessage(string.Join(Environment.NewLine, restoreWarnings))
                    : string.Empty;
                setting.LastStatus = result.Status;
                setting.LastErrorMessage = result.ErrorMessage;
                await _repo.UpdateAsync(setting, cancellationToken).ConfigureAwait(false);
                await _auditService.LogAsync(
                    nameof(BackupSetting), setting.Id, "Restore", null, result, 1, "System",
                    $"Database restore data committed from {backupPath}; {restoreReport.TableCount} tables and {restoreReport.RowCount} rows restored." +
                    (restoreWarnings.Count > 0 ? $" Warnings: {string.Join(" ", restoreWarnings)}" : string.Empty),
                    cancellationToken).ConfigureAwait(false);
                return new BackupRestoreResult
                {
                    DataCommitted = true,
                    TableCount = restoreReport.TableCount,
                    RowCount = restoreReport.RowCount,
                    Warnings = restoreWarnings
                };
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && restoreReport?.DataCommitted != true)
            {
                throw;
            }
            catch (Exception exception)
            {
                if (restoreReport?.DataCommitted == true)
                {
                    var warnings = restoreReport.Warnings.Concat(skippedArchiveWarnings).ToList();
                    warnings.Add($"The data transaction was committed, but restore status reporting encountered an error: {exception.Message}");
                    result.CompletedAt = DateTime.UtcNow;
                    result.Status = "SuccessWithWarnings";
                    result.FilePath = backupPath ?? string.Empty;
                    result.ErrorMessage = LimitStatusMessage(string.Join(Environment.NewLine, warnings));
                    setting.LastStatus = result.Status;
                    setting.LastErrorMessage = result.ErrorMessage;

                    try
                    {
                        await _repo.UpdateAsync(setting, CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                        // Preserve the committed restore outcome even if status persistence is unavailable.
                    }

                    try
                    {
                        await _auditService.LogAsync(
                            nameof(BackupSetting), setting.Id, "Restore", null, result, 1, "System",
                            $"Database restore data was committed from {backupPath ?? "the selected backup"}; status reporting warning: {exception.Message}",
                            CancellationToken.None).ConfigureAwait(false);
                    }
                    catch
                    {
                        // The returned outcome remains the operator-facing source of truth.
                    }

                    return new BackupRestoreResult
                    {
                        DataCommitted = true,
                        TableCount = restoreReport.TableCount,
                        RowCount = restoreReport.RowCount,
                        Warnings = warnings
                    };
                }

                result.CompletedAt = DateTime.UtcNow;
                result.Status = "Failed";
                result.ErrorMessage = LimitStatusMessage(exception.Message);
                setting.LastStatus = result.Status;
                setting.LastErrorMessage = result.ErrorMessage;
                await _repo.UpdateAsync(setting, cancellationToken).ConfigureAwait(false);
                await _auditService.LogAsync(
                    nameof(BackupSetting), setting.Id, "Restore", null, result, 1, "System",
                    $"Database restore failed: {result.ErrorMessage}", cancellationToken).ConfigureAwait(false);
                return new BackupRestoreResult { ErrorMessage = result.ErrorMessage };
            }
        }

        private static void ValidateDatabaseOnlySetting(BackupSetting setting)
        {
            if (!string.Equals(setting.StorageType, "Local", StringComparison.OrdinalIgnoreCase))
            {
                throw new NotSupportedException("Only local backup storage is supported by the MySQL database provider.");
            }

            if (!setting.IncludeDatabase)
            {
                throw new InvalidOperationException("Enable Include Database to create or restore a database backup.");
            }

            if (setting.IncludeFiles || setting.IncludeLogs || setting.IncludeImages)
            {
                throw new NotSupportedException(
                    "This provider creates database-only backups. Turn off Include Files, Include Logs, and Include Images for this setting.");
            }

            if (setting.EncryptBackup)
            {
                throw new NotSupportedException("Encrypted backup archives are not supported; the operation was refused rather than writing an unencrypted archive.");
            }
        }

        private static string ResolveBackupDirectory(string backupPath)
        {
            if (string.IsNullOrWhiteSpace(backupPath))
            {
                throw new InvalidOperationException("A local Backup Path is required.");
            }

            var fullPath = Path.GetFullPath(backupPath);
            if (string.Equals(Path.GetExtension(fullPath), ".zip", StringComparison.OrdinalIgnoreCase))
            {
                return Path.GetDirectoryName(fullPath) ?? Directory.GetCurrentDirectory();
            }
            return fullPath;
        }

        private static string ResolveLegacyBackupDirectory(string backupPath)
        {
            var legacyDirectory = Path.GetDirectoryName(backupPath) ?? Path.GetTempPath();
            return Path.GetFullPath(legacyDirectory);
        }

        private static string? PruneExpiredArchives(
            string backupDirectory,
            string legacyBackupDirectory,
            string backupName,
            int retentionDays,
            string currentArchivePath)
        {
            if (retentionDays <= 0)
            {
                return null;
            }

            try
            {
                var cutoffUtc = DateTime.UtcNow.AddDays(-retentionDays);
                var currentArchiveFullPath = Path.GetFullPath(currentArchivePath);
                var pathComparison = OperatingSystem.IsWindows()
                    ? StringComparison.OrdinalIgnoreCase
                    : StringComparison.Ordinal;
                var pathComparer = OperatingSystem.IsWindows()
                    ? StringComparer.OrdinalIgnoreCase
                    : StringComparer.Ordinal;

                // Reparse-point checks and path-based deletes are not atomic across supported operating systems.
                // Protect both configured roots, their ancestors, and nested legacy folders from untrusted writes/renames.
                foreach (var archive in FindCurrentArchives(backupDirectory, backupName))
                {
                    if (string.Equals(archive.FilePath, currentArchiveFullPath, pathComparison) ||
                        archive.CreatedAtUtc >= cutoffUtc)
                    {
                        continue;
                    }

                    File.Delete(archive.FilePath);
                }

                foreach (var legacyRoot in new[] { backupDirectory, legacyBackupDirectory }.Distinct(pathComparer))
                {
                    foreach (var archive in FindLegacyArchives(legacyRoot, backupName))
                    {
                        if (string.Equals(archive.FilePath, currentArchiveFullPath, pathComparison) ||
                            archive.CreatedAtUtc >= cutoffUtc)
                        {
                            continue;
                        }

                        File.Delete(archive.FilePath);
                    }
                }

                return null;
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or SecurityException)
            {
                return LimitStatusMessage(
                    $"Backup was created, but expired archive cleanup could not be completed: {exception.Message}");
            }
        }

        private static bool TryGetArchiveCreatedAtUtc(
            string fileName,
            string prefix,
            out DateTime createdAtUtc)
        {
            createdAtUtc = default;
            if (!fileName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var timestampAndId = fileName[prefix.Length..^4];
            var separatorIndex = timestampAndId.LastIndexOf('_');
            if (separatorIndex != 19 || timestampAndId.Length - separatorIndex - 1 != 32 ||
                !Guid.TryParseExact(timestampAndId[(separatorIndex + 1)..], "N", out _))
            {
                return false;
            }

            return DateTime.TryParseExact(
                timestampAndId[..separatorIndex],
                "yyyyMMdd_HHmmss_fff",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out createdAtUtc);
        }

        private static IReadOnlyList<string> FindRestoreArchives(
            string backupDirectory,
            string backupName,
            DateTime? restorePoint,
            bool includeCurrentFormat)
        {
            var candidates = new List<(string FilePath, DateTime CreatedAtUtc)>();
            if (includeCurrentFormat)
            {
                candidates.AddRange(FindCurrentArchives(backupDirectory, backupName));
            }
            candidates.AddRange(FindLegacyArchives(backupDirectory, backupName));

            var cutoffUtc = restorePoint?.ToUniversalTime();
            return candidates
                .Select(candidate => new FileInfo(candidate.FilePath))
                .Where(file => cutoffUtc == null || file.LastWriteTimeUtc <= cutoffUtc.Value)
                .OrderByDescending(file => file.LastWriteTimeUtc)
                .Select(file => file.FullName)
                .ToList();
        }

        private static IReadOnlyList<(string FilePath, DateTime CreatedAtUtc)> FindCurrentArchives(
            string backupDirectory,
            string backupName)
        {
            var archives = new List<(string FilePath, DateTime CreatedAtUtc)>();
            var fullDirectory = Path.GetFullPath(backupDirectory);
            if (!Directory.Exists(fullDirectory))
            {
                if (File.Exists(fullDirectory))
                {
                    throw new IOException("The configured backup directory was replaced by a file.");
                }

                return archives;
            }

            if (IsReparsePointDirectory(fullDirectory))
            {
                return archives;
            }

            var prefix = MySqlDatabaseBackupProvider.GetBackupFileNamePrefix(backupName);
            foreach (var archivePath in Directory.EnumerateFiles(fullDirectory, "*.zip", SearchOption.TopDirectoryOnly))
            {
                if (IsReparsePointArchive(archivePath) ||
                    !TryGetArchiveCreatedAtUtc(Path.GetFileName(archivePath), prefix, out var createdAtUtc))
                {
                    continue;
                }

                archives.Add((Path.GetFullPath(archivePath), createdAtUtc));
            }

            return archives;
        }

        private static IReadOnlyList<(string FilePath, DateTime CreatedAtUtc)> FindLegacyArchives(
            string legacyRoot,
            string backupName)
        {
            var archives = new List<(string FilePath, DateTime CreatedAtUtc)>();
            var fullRoot = Path.GetFullPath(legacyRoot);
            if (!Directory.Exists(fullRoot))
            {
                if (File.Exists(fullRoot))
                {
                    throw new IOException("The legacy backup directory was replaced by a file.");
                }

                return archives;
            }

            if (IsReparsePointDirectory(fullRoot) ||
                !TryGetLegacySearchLocation(fullRoot, backupName, out var searchDirectory, out var fileNamePrefix))
            {
                return archives;
            }

            if (!Directory.Exists(searchDirectory))
            {
                if (File.Exists(searchDirectory))
                {
                    throw new IOException("A legacy backup subdirectory was replaced by a file.");
                }

                return archives;
            }

            if (HasReparsePointDirectoryBetween(fullRoot, searchDirectory))
            {
                return archives;
            }

            foreach (var archivePath in Directory.EnumerateFiles(searchDirectory, "*.zip", SearchOption.TopDirectoryOnly))
            {
                if (IsReparsePointArchive(archivePath) ||
                    !TryGetLegacyArchiveCreatedAtUtc(Path.GetFileName(archivePath), fileNamePrefix, out var createdAtUtc))
                {
                    continue;
                }

                archives.Add((Path.GetFullPath(archivePath), createdAtUtc));
            }

            return archives;
        }

        private static bool TryGetLegacySearchLocation(
            string legacyRoot,
            string backupName,
            out string searchDirectory,
            out string fileNamePrefix)
        {
            searchDirectory = string.Empty;
            fileNamePrefix = string.Empty;
            if (!IsLegacyNamePathSafe(backupName))
            {
                return false;
            }

            const string timestampPlaceholder = "20000101_000000.zip";
            try
            {
                var fullRoot = Path.GetFullPath(legacyRoot);
                var legacyPath = Path.GetFullPath(Path.Combine(
                    fullRoot,
                    $"MMNextPOS_Backup_{backupName}_{timestampPlaceholder}"));
                if (!IsPathWithinDirectory(fullRoot, legacyPath))
                {
                    return false;
                }

                var directory = Path.GetDirectoryName(legacyPath);
                var fileName = Path.GetFileName(legacyPath);
                if (directory == null || !fileName.EndsWith(timestampPlaceholder, StringComparison.Ordinal))
                {
                    return false;
                }

                searchDirectory = directory;
                fileNamePrefix = fileName[..^timestampPlaceholder.Length];
                return true;
            }
            catch (Exception exception) when (
                exception is ArgumentException or IOException or NotSupportedException)
            {
                return false;
            }
        }

        private static bool IsLegacyNamePathSafe(string backupName)
        {
            if (string.IsNullOrWhiteSpace(backupName) ||
                backupName.Any(character => char.IsControl(character) || "<>:\"|?*".Contains(character)))
            {
                return false;
            }

            return backupName
                .Split(new[] { '/', '\\' }, StringSplitOptions.None)
                .All(segment => segment.Length > 0 && segment != "." && segment != ".." &&
                                !segment.EndsWith('.') && !segment.EndsWith(' '));
        }

        private static bool IsPathWithinDirectory(string directory, string path)
        {
            var fullDirectory = Path.GetFullPath(directory);
            var fullPath = Path.GetFullPath(path);
            var relativePath = Path.GetRelativePath(fullDirectory, fullPath);
            if (Path.IsPathRooted(relativePath) || relativePath == "..")
            {
                return false;
            }

            return !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) &&
                   !relativePath.StartsWith($"..{Path.AltDirectorySeparatorChar}", StringComparison.Ordinal);
        }

        private static bool HasReparsePointDirectoryBetween(string root, string directory)
        {
            var fullRoot = Path.GetFullPath(root);
            var fullDirectory = Path.GetFullPath(directory);
            if (!IsPathWithinDirectory(fullRoot, fullDirectory) || IsReparsePointDirectory(fullRoot))
            {
                return true;
            }

            var relativePath = Path.GetRelativePath(fullRoot, fullDirectory);
            if (relativePath == ".")
            {
                return false;
            }

            var currentDirectory = fullRoot;
            foreach (var segment in relativePath.Split(
                         new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                if (segment == "." || segment == "..")
                {
                    return true;
                }

                currentDirectory = Path.Combine(currentDirectory, segment);
                if (Directory.Exists(currentDirectory) && IsReparsePointDirectory(currentDirectory))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryGetLegacyArchiveCreatedAtUtc(
            string fileName,
            string exactFileNamePrefix,
            out DateTime createdAtUtc)
        {
            createdAtUtc = default;
            var prefixComparison = OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;
            if (!fileName.StartsWith(exactFileNamePrefix, prefixComparison) ||
                !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var timestamp = fileName[exactFileNamePrefix.Length..^4];
            return DateTime.TryParseExact(
                timestamp,
                "yyyyMMdd_HHmmss",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out createdAtUtc);
        }

        private static bool IsReparsePointArchive(string archivePath)
        {
            try
            {
                return (File.GetAttributes(archivePath) & FileAttributes.ReparsePoint) != 0;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
        }

        private static bool IsReparsePointDirectory(string directoryPath)
        {
            try
            {
                return (File.GetAttributes(directoryPath) & FileAttributes.ReparsePoint) != 0;
            }
            catch (FileNotFoundException)
            {
                return true;
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;
            }
            catch (IOException)
            {
                return true;
            }
        }

        private static DateTime CalculateNextRun(BackupSetting setting, DateTime nowLocal)
        {
            var nextRun = nowLocal.Date.Add(setting.ExecutionTime);
            switch (setting.Frequency)
            {
                case "Daily":
                    if (nextRun <= nowLocal)
                    {
                        nextRun = nextRun.AddDays(1);
                    }
                    return nextRun;
                case "Weekly":
                    nextRun = nowLocal.Date.AddDays(((int)DayOfWeek.Monday - (int)nowLocal.DayOfWeek + 7) % 7)
                        .Add(setting.ExecutionTime);
                    return nextRun <= nowLocal ? nextRun.AddDays(7) : nextRun;
                case "Monthly":
                    nextRun = new DateTime(nowLocal.Year, nowLocal.Month, 1).Add(setting.ExecutionTime);
                    return nextRun <= nowLocal ? nextRun.AddMonths(1) : nextRun;
                default:
                    return DateTime.MaxValue;
            }
        }

        private static string LimitStatusMessage(string message)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                return "The backup operation failed without an error message.";
            }
            return message.Length <= MaximumStatusMessageLength ? message : message[..MaximumStatusMessageLength];
        }
    }
}
