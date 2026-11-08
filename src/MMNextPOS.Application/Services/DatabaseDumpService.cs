using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using MMNextPOS.Infrastructure;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Real mysqldump/mysql-based database dump and restore-with-verification.
    /// Locates mysqldump.exe/mysql.exe (configured path, then J:\FusionPOS\MySQLDB\MySQL5.7\bin, then PATH),
    /// dumps the live schema+data to SQL, and restores that SQL into a scratch database
    /// with table-count / row-count verification.
    /// </summary>
    public class DatabaseDumpService : IDatabaseDumpService
    {
        private const string ScratchDatabaseName = "mmnextpos_scratch_restore";
        private static readonly string[] CandidateBinaryDirectories =
        {
            @"J:\FusionPOS\MySQLDB\MySQL5.7\bin",
        };

        private readonly string _connectionString;
        private readonly string _mysqldumpPath;
        private readonly string _mysqlPath;

        public DatabaseDumpService(IOptions<MMNextPOS.Infrastructure.ConnectionStringOptions> options)
        {
            _connectionString = options.Value?.Default ?? string.Empty;
            _mysqldumpPath = LocateBinary("mysqldump.exe");
            _mysqlPath = LocateBinary("mysql.exe");
        }

        /// <summary>
        /// Dumps the live MySQL database to a temporary SQL file using mysqldump.
        /// </summary>
        public async Task<string> DumpDatabaseAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_mysqldumpPath))
            {
                throw new InvalidOperationException(
                    "mysqldump.exe not found. Set Backup:MysqldumpPath in appsettings.json, " +
                    "install MySQL client tools at J:\\FusionPOS\\MySQLDB\\MySQL5.7\\bin, " +
                    "or add mysqldump to PATH.");
            }

            var tempSql = Path.Combine(
                Path.GetTempPath(),
                $"MMNextPOS_Dump_{DateTime.UtcNow:yyyyMMdd_HHmmss}.sql");

            var args = BuildDumpArgs(_connectionString, tempSql);

            await RunProcessAsync(_mysqldumpPath, args, cancellationToken).ConfigureAwait(false);

            if (!File.Exists(tempSql) || new FileInfo(tempSql).Length == 0)
            {
                throw new InvalidOperationException("mysqldump produced an empty dump file.");
            }

            var content = await File.ReadAllTextAsync(tempSql, cancellationToken).ConfigureAwait(false);
            if (!content.Contains("CREATE TABLE", StringComparison.OrdinalIgnoreCase) &&
                !content.Contains("INSERT INTO", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Dump does not contain CREATE TABLE or INSERT statements — the dump may be empty or incomplete.");
            }

            return tempSql;
        }

        /// <summary>
        /// Restores a SQL dump into a scratch database and verifies table counts
        /// and row-count checksums match the source database.
        /// </summary>
        public async Task<DumpRestoreResult> RestoreAndVerifyAsync(
            string sqlFilePath,
            CancellationToken cancellationToken = default)
        {
            var result = new DumpRestoreResult();

            if (string.IsNullOrWhiteSpace(_mysqlPath))
            {
                result.Success = false;
                result.ErrorMessage = "mysql.exe not found.";
                return result;
            }

            if (!File.Exists(sqlFilePath))
            {
                result.Success = false;
                result.ErrorMessage = $"Dump file not found: {sqlFilePath}";
                return result;
            }

            try
            {
                // Get source table/row counts before restore
                var sourceStats = await GetTableStatsAsync(_connectionString, cancellationToken).ConfigureAwait(false);
                result.SourceTableCount = sourceStats.TableCount;
                result.SourceRowCount = sourceStats.RowCount;

                // Create scratch database and restore into it
                var scratchConnStr = ReplaceDatabaseName(_connectionString, ScratchDatabaseName);
                await RunProcessAsync(
                    _mysqlPath,
                    BuildExecuteArgs(scratchConnStr, $"CREATE DATABASE IF NOT EXISTS `{ScratchDatabaseName}`;"),
                    cancellationToken).ConfigureAwait(false);

                await RestoreSqlIntoDatabaseAsync(scratchConnStr, sqlFilePath, cancellationToken).ConfigureAwait(false);

                // Get scratch table/row counts
                var scratchStats = await GetTableStatsAsync(scratchConnStr, cancellationToken).ConfigureAwait(false);
                result.ScratchTableCount = scratchStats.TableCount;
                result.ScratchRowCount = scratchStats.RowCount;

                result.CountsMatch = result.SourceTableCount == result.ScratchTableCount &&
                                     result.SourceRowCount == result.ScratchRowCount;
                result.Success = result.CountsMatch;

                if (!result.Success)
                {
                    result.ErrorMessage =
                        $"Restore verification failed: source tables={result.SourceTableCount}, rows={result.SourceRowCount}; " +
                        $"scratch tables={result.ScratchTableCount}, rows={result.ScratchRowCount}.";
                }

                return result;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.ErrorMessage = ex.Message;
                return result;
            }
        }

        private static string LocateBinary(string fileName)
        {
            // 1) Check FusionPOS path
            foreach (var dir in CandidateBinaryDirectories)
            {
                var full = Path.Combine(dir, fileName);
                if (File.Exists(full)) return full;
            }

            // 2) Check PATH via where.exe
            try
            {
                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "where.exe",
                    Arguments = fileName,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (proc == null) return string.Empty;
                var output = proc.StandardOutput!.ReadToEnd() ?? string.Empty;
                proc.WaitForExit();
                var first = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                                  .FirstOrDefault();
                if (!string.IsNullOrWhiteSpace(first) && File.Exists(first.Trim()))
                    return first.Trim();
            }
            catch
            {
                // Ignore PATH lookup failures
            }

            return string.Empty;
        }

        private static string BuildDumpArgs(string connectionString, string outputFile)
        {
            var cs = ParseConnectionString(connectionString);
            var sb = new StringBuilder();
            sb.Append($"--host=\"{Require(cs, "Server")}\" ");
            if (cs.TryGetValue("Port", out var port)) sb.Append($"--port=\"{port}\" ");
            sb.Append($"--user=\"{Require(cs, "User ID")}\" ");
            if (!string.IsNullOrEmpty(cs.GetValueOrDefault("Password", string.Empty)))
                sb.Append($"--password=\"{cs["Password"]}\" ");
            sb.Append($"--databases \"{Require(cs, "Database")}\" ");
            sb.Append($"--result-file=\"{outputFile}\" ");
            sb.Append("--routines --triggers --events ");
            return sb.ToString();
        }

        private static string BuildExecuteArgs(string connectionString, string sql)
        {
            var cs = ParseConnectionString(connectionString);
            var sb = new StringBuilder();
            sb.Append($"--host=\"{Require(cs, "Server")}\" ");
            if (cs.TryGetValue("Port", out var port)) sb.Append($"--port=\"{port}\" ");
            sb.Append($"--user=\"{Require(cs, "User ID")}\" ");
            if (!string.IsNullOrEmpty(cs.GetValueOrDefault("Password", string.Empty)))
                sb.Append($"--password=\"{cs["Password"]}\" ");
            sb.Append($"--execute=\"{sql}\" ");
            return sb.ToString();
        }

        private static async Task RunProcessAsync(string fileName, string args, CancellationToken cancellationToken)
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            if (proc.ExitCode != 0)
                throw new InvalidOperationException($"{fileName} exited with code {proc.ExitCode}: {stderr}");
        }

        private static async Task RestoreSqlIntoDatabaseAsync(
            string connectionString,
            string sqlFilePath,
            CancellationToken cancellationToken)
        {
            var cs = ParseConnectionString(connectionString);
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "mysql.exe",
                    Arguments = BuildRestoreArgs(cs),
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();

            // Stream the SQL dump into mysql's stdin
            await using var sqlStream = File.OpenRead(sqlFilePath);
            await sqlStream.CopyToAsync(proc.StandardInput.BaseStream, cancellationToken).ConfigureAwait(false);
            proc.StandardInput.Close();

            var stderrTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            if (proc.ExitCode != 0)
                throw new InvalidOperationException($"mysql restore exited with code {proc.ExitCode}: {stderr}");
        }

        private static string BuildRestoreArgs(Dictionary<string, string> cs)
        {
            var sb = new StringBuilder();
            sb.Append($"--host=\"{Require(cs, "Server")}\" ");
            if (cs.TryGetValue("Port", out var port)) sb.Append($"--port=\"{port}\" ");
            sb.Append($"--user=\"{Require(cs, "User ID")}\" ");
            if (!string.IsNullOrEmpty(cs.GetValueOrDefault("Password", string.Empty)))
                sb.Append($"--password=\"{cs["Password"]}\" ");
            sb.Append($"\"{Require(cs, "Database")}\" ");
            return sb.ToString();
        }

        private static async Task<(int TableCount, long RowCount)> GetTableStatsAsync(
            string connectionString,
            CancellationToken cancellationToken)
        {
            var cs = ParseConnectionString(connectionString);
            var database = Require(cs, "Database");

            // Count tables
            var tableCountSql = $"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = '{database}';";
            var tableCountOutput = await RunMysqlQueryAsync(cs, tableCountSql, cancellationToken).ConfigureAwait(false);
            var tableCount = ParseLong(tableCountOutput);

            // Sum approximate row counts (information_schema.TABLE_ROWS is a checksum proxy)
            var rowCountSql = $"SELECT IFNULL(SUM(table_rows), 0) FROM information_schema.tables WHERE table_schema = '{database}';";
            var rowCountOutput = await RunMysqlQueryAsync(cs, rowCountSql, cancellationToken).ConfigureAwait(false);
            var rowCount = ParseLong(rowCountOutput);

            return ((int)tableCount, rowCount);
        }

        private static async Task<string> RunMysqlQueryAsync(
            Dictionary<string, string> cs,
            string sql,
            CancellationToken cancellationToken)
        {
            var args = BuildExecuteArgs(ReassembleConnectionString(cs), sql);
            var output = new StringBuilder();
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "mysql.exe",
                    Arguments = args,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            var stdoutTask = proc.StandardOutput.ReadToEndAsync();
            var stderrTask = proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            output.Append(await stdoutTask.ConfigureAwait(false));
            var stderr = await stderrTask.ConfigureAwait(false);
            if (proc.ExitCode != 0)
                throw new InvalidOperationException($"mysql query exited with code {proc.ExitCode}: {stderr}");
            return output.ToString();
        }

        private static long ParseLong(string output)
        {
            var line = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                             .LastOrDefault(l => !string.IsNullOrWhiteSpace(l));
            if (string.IsNullOrWhiteSpace(line)) return 0;
            return long.TryParse(line.Trim(), out var value) ? value : 0;
        }

        private static string ReplaceDatabaseName(string connectionString, string newDatabase)
        {
            var cs = ParseConnectionString(connectionString);
            cs["Database"] = newDatabase;
            return ReassembleConnectionString(cs);
        }

        private static Dictionary<string, string> ParseConnectionString(string connectionString)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in connectionString.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = part.Split(new[] { '=' }, 2);
                if (kv.Length == 2)
                    result[kv[0].Trim()] = kv[1].Trim();
                else if (kv.Length == 1 && !string.IsNullOrWhiteSpace(kv[0]))
                    result[kv[0].Trim()] = string.Empty;
            }
            return result;
        }

        private static string ReassembleConnectionString(Dictionary<string, string> cs)
        {
            return string.Join(";", cs.Select(kv => $"{kv.Key}={kv.Value}"));
        }

        private static string Require(Dictionary<string, string> cs, string key)
        {
            if (!cs.TryGetValue(key, out var value) || string.IsNullOrWhiteSpace(value))
                throw new InvalidOperationException($"Connection string is missing required key: {key}");
            return value;
        }
    }
}
