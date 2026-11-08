using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Result of a backup restore-and-verify operation.
    /// </summary>
    public class DumpRestoreResult
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public int SourceTableCount { get; set; }
        public int ScratchTableCount { get; set; }
        public long SourceRowCount { get; set; }
        public long ScratchRowCount { get; set; }
        public bool CountsMatch { get; set; }
    }

    /// <summary>
    /// Real mysqldump/mysql-based database dump and restore-with-verification.
    /// Locates the MySQL client binaries, dumps the live schema+data to SQL,
    /// and can restore that SQL into a scratch database and verify table counts
    /// and row-count checksums match the source database.
    /// </summary>
    public interface IDatabaseDumpService
    {
        /// <summary>
        /// Dumps the live MySQL database to a temporary SQL file using mysqldump.
        /// </summary>
        /// <returns>Path to the temporary SQL dump file.</returns>
        Task<string> DumpDatabaseAsync(CancellationToken cancellationToken = default);

        /// <summary>
        /// Restores a SQL dump into a scratch database and verifies table counts
        /// and row-count checksums match the source database.
        /// </summary>
        Task<DumpRestoreResult> RestoreAndVerifyAsync(string sqlFilePath, CancellationToken cancellationToken = default);
    }
}
