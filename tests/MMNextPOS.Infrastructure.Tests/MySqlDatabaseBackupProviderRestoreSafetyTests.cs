using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Infrastructure;

namespace MMNextPOS.Infrastructure.Tests;

public sealed class MySqlDatabaseBackupProviderRestoreSafetyTests
{
    [Fact]
    public async Task DisableForeignKeyChecks_FailureStillTracksThatChecksMayBeDisabled()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        var serverAppliedChange = false;
        var expectedException = new IOException("Connection failed after the server applied the request.");

        var actualException = await Assert.ThrowsAsync<IOException>(() => state.DisableForeignKeyChecksAsync(
            _ =>
            {
                Assert.True(state.ForeignKeyChecksMayBeDisabled);
                serverAppliedChange = true;
                return Task.FromException(expectedException);
            },
            CancellationToken.None));

        Assert.Same(expectedException, actualException);
        Assert.True(serverAppliedChange);
        Assert.True(state.ForeignKeyChecksMayBeDisabled);
    }

    [Fact]
    public async Task CommitFailureAfterServerCommit_PreventsCreatedTableCleanup()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        var serverCommitted = false;
        var expectedException = new IOException("Commit succeeded remotely but its response was lost.");

        var actualException = await Assert.ThrowsAsync<IOException>(() => state.CommitAsync(
            _ =>
            {
                Assert.True(state.CommitStarted);
                serverCommitted = true;
                return Task.FromException(expectedException);
            },
            CancellationToken.None));

        Assert.Same(expectedException, actualException);
        Assert.True(serverCommitted);
        Assert.True(state.CommitStarted);
        Assert.False(state.DataTransactionCommitted);
        Assert.False(state.CanRemoveCreatedTables);
    }

    [Fact]
    public async Task AutoIncrementFailureAfterCommit_ReturnsCommittedReportWithDistinctWarning()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        var restoredRowsAreCommitted = false;
        await state.CommitAsync(
            _ =>
            {
                restoredRowsAreCommitted = true;
                return Task.CompletedTask;
            },
            CancellationToken.None);
        var expectedException = new IOException("AUTO_INCREMENT permission denied.");

        var report = await MySqlDatabaseBackupProvider.CreateCommittedRestoreReportAsync(
            state,
            tableCount: 1,
            rowCount: 4,
            new[] { (TableName: "Products", AutoIncrement: 100UL) },
            (_, _) => Task.FromException(expectedException));

        Assert.True(restoredRowsAreCommitted);
        Assert.True(state.DataTransactionCommitted);
        Assert.True(report.DataCommitted);
        Assert.Equal(1, report.TableCount);
        Assert.Equal(4, report.RowCount);
        var warning = Assert.Single(report.Warnings);
        Assert.Contains("AUTO_INCREMENT", warning, StringComparison.Ordinal);
        Assert.Contains("Products", warning, StringComparison.Ordinal);
        Assert.Contains("committed", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedException.Message, warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ForeignKeyChecksReenableFailureAfterCommit_ReturnsCommittedReportWithWarning()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        await state.DisableForeignKeyChecksAsync(_ => Task.CompletedTask, CancellationToken.None);
        await state.CommitAsync(_ => Task.CompletedTask, CancellationToken.None);
        var expectedException = new IOException("Permission denied while re-enabling foreign key checks.");

        var report = await MySqlDatabaseBackupProvider.CompleteRestoreAsync(
            state,
            restoreException: null,
            createdTableCleanupException: null,
            foreignKeyChecksRestoreException: expectedException,
            tableCount: 2,
            rowCount: 5,
            new[] { (TableName: "Products", AutoIncrement: 100UL) },
            (_, _) => Task.CompletedTask);

        Assert.True(report.DataCommitted);
        Assert.Equal(2, report.TableCount);
        Assert.Equal(5, report.RowCount);
        var warning = Assert.Single(report.Warnings);
        Assert.Contains("FOREIGN_KEY_CHECKS", warning, StringComparison.Ordinal);
        Assert.Contains("re-enabled", warning, StringComparison.Ordinal);
        Assert.Contains("committed", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedException.Message, warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostCommitRestoreStepFailure_ReturnsCommittedReportWithWarning()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        await state.CommitAsync(_ => Task.CompletedTask, CancellationToken.None);
        var expectedException = new IOException("A post-commit restore step failed.");

        var report = await MySqlDatabaseBackupProvider.CompleteRestoreAsync(
            state,
            restoreException: expectedException,
            createdTableCleanupException: null,
            foreignKeyChecksRestoreException: null,
            tableCount: 1,
            rowCount: 3,
            System.Array.Empty<(string TableName, ulong AutoIncrement)>(),
            (_, _) => Task.CompletedTask);

        Assert.True(report.DataCommitted);
        Assert.Equal(1, report.TableCount);
        Assert.Equal(3, report.RowCount);
        var warning = Assert.Single(report.Warnings);
        Assert.Contains("post-commit restore step failed", warning, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("transaction scope", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("committed", warning, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(expectedException.Message, warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TransactionDisposalFailureWithUncertainCommit_RemainsRestoreFailure()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        var expectedException = new IOException("Commit outcome is uncertain.");

        await Assert.ThrowsAsync<IOException>(() => state.CommitAsync(
            _ => Task.FromException(expectedException),
            CancellationToken.None));

        var actualException = await Assert.ThrowsAsync<IOException>(() =>
            MySqlDatabaseBackupProvider.CompleteRestoreAsync(
                state,
                restoreException: expectedException,
                createdTableCleanupException: null,
                foreignKeyChecksRestoreException: null,
                tableCount: 1,
                rowCount: 3,
                System.Array.Empty<(string TableName, ulong AutoIncrement)>(),
                (_, _) => Task.CompletedTask));

        Assert.Same(expectedException, actualException);
        Assert.True(state.CommitStarted);
        Assert.False(state.DataTransactionCommitted);
        Assert.False(state.CanRemoveCreatedTables);
    }

    [Fact]
    public async Task ForeignKeyChecksReenableFailureBeforeCommit_RemainsRestoreFailure()
    {
        var state = new MySqlDatabaseBackupProvider.RestoreAttemptState();
        await state.DisableForeignKeyChecksAsync(_ => Task.CompletedTask, CancellationToken.None);
        var expectedException = new IOException("Permission denied while re-enabling foreign key checks.");

        var actualException = await Assert.ThrowsAsync<IOException>(() =>
            MySqlDatabaseBackupProvider.CompleteRestoreAsync(
            state,
            restoreException: null,
            createdTableCleanupException: null,
            foreignKeyChecksRestoreException: expectedException,
            tableCount: 2,
            rowCount: 5,
            System.Array.Empty<(string TableName, ulong AutoIncrement)>(),
            (_, _) => Task.CompletedTask));

        Assert.Same(expectedException, actualException);
    }

    [Fact]
    public async Task CreateFailureWithExistingObject_DoesNotTrackItAndReportsUnownedResidue()
    {
        var trackedTables = new System.Collections.Generic.List<string>();
        var createException = new IOException("The response was lost after the server created the table.");

        var actualException = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MySqlDatabaseBackupProvider.CreateTableAndTrackAsync(
                "ConcurrentTable",
                _ => Task.FromException(createException),
                _ => Task.FromResult(true),
                trackedTables.Add,
                CancellationToken.None));

        Assert.Contains("Ownership cannot be confirmed", actualException.Message);
        Assert.Contains("will not be dropped", actualException.Message);
        Assert.Same(createException, actualException.InnerException);
        Assert.Empty(trackedTables);
    }

    [Fact]
    public async Task CreateFailureAndFailedResidueProbe_ReportsThatTableMayRemain()
    {
        var trackedTables = new System.Collections.Generic.List<string>();
        var createException = new IOException("CREATE response was lost.");
        var probeException = new IOException("Connection was lost before residue could be checked.");

        var actualException = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            MySqlDatabaseBackupProvider.CreateTableAndTrackAsync(
                "UnverifiedTable",
                _ => Task.FromException(createException),
                _ => Task.FromException<bool>(probeException),
                trackedTables.Add,
                CancellationToken.None));

        Assert.Contains("The table may remain", actualException.Message);
        Assert.Contains("will not be dropped", actualException.Message);
        var innerExceptions = Assert.IsType<AggregateException>(actualException.InnerException).InnerExceptions;
        Assert.Same(createException, innerExceptions[0]);
        Assert.Same(probeException, innerExceptions[1]);
        Assert.Empty(trackedTables);
    }

    [Fact]
    public async Task CreateFailureWithNoObject_PreservesOriginalFailureWithoutTracking()
    {
        var trackedTables = new System.Collections.Generic.List<string>();
        var createException = new IOException("CREATE failed before creating a table.");

        var actualException = await Assert.ThrowsAsync<IOException>(() =>
            MySqlDatabaseBackupProvider.CreateTableAndTrackAsync(
                "MissingTable",
                _ => Task.FromException(createException),
                _ => Task.FromResult(false),
                trackedTables.Add,
                CancellationToken.None));

        Assert.Same(createException, actualException);
        Assert.Empty(trackedTables);
    }

    [Fact]
    public async Task CreateSuccess_TracksTableOnlyAfterServerAcknowledgement()
    {
        var trackedTables = new System.Collections.Generic.List<string>();
        var createAcknowledged = false;

        await MySqlDatabaseBackupProvider.CreateTableAndTrackAsync(
            "CreatedTable",
            _ =>
            {
                createAcknowledged = true;
                return Task.CompletedTask;
            },
            _ => throw new Xunit.Sdk.XunitException("A successful CREATE should not need an outcome probe."),
            tableName =>
            {
                Assert.True(createAcknowledged);
                trackedTables.Add(tableName);
            },
            CancellationToken.None);

        Assert.Equal(new[] { "CreatedTable" }, trackedTables);
    }

    [Fact]
    public void CombineRestoreFailures_PreservesRestoreAndForeignKeyReenableErrors()
    {
        var restoreException = new IOException("Restore failed.");
        var foreignKeyException = new IOException("Foreign key checks could not be re-enabled.");

        var combinedException = Assert.IsType<AggregateException>(
            MySqlDatabaseBackupProvider.CombineRestoreFailures(restoreException, null, foreignKeyException));

        Assert.Equal(2, combinedException.InnerExceptions.Count);
        Assert.Same(restoreException, combinedException.InnerExceptions[0]);
        Assert.Same(foreignKeyException, combinedException.InnerExceptions[1]);
    }
}
