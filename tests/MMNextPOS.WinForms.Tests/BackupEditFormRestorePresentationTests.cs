using MMNextPOS.Application.Services;
using MMNextPOS.WinForms;

namespace MMNextPOS.WinForms.Tests;

public sealed class BackupEditFormRestorePresentationTests
{
    [Fact]
    public void CommittedRestoreWithWarnings_IsPresentedAsInformationalSuccess()
    {
        const string warning = "Data restore was committed, but FOREIGN_KEY_CHECKS could not be re-enabled: permission denied.";
        var presentation = BackupEditForm.GetRestoreResultPresentation(new BackupRestoreResult
        {
            DataCommitted = true,
            TableCount = 2,
            RowCount = 5,
            Warnings = new[] { warning }
        });

        Assert.False(presentation.IsError);
        Assert.Contains("Restore data was committed", presentation.Message, StringComparison.Ordinal);
        Assert.Contains(warning, presentation.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void UncommittedRestore_IsPresentedAsError()
    {
        var presentation = BackupEditForm.GetRestoreResultPresentation(new BackupRestoreResult
        {
            ErrorMessage = "Commit did not complete."
        });

        Assert.True(presentation.IsError);
        Assert.Contains("did not confirm", presentation.Message, StringComparison.Ordinal);
        Assert.Contains("Commit did not complete.", presentation.Message, StringComparison.Ordinal);
    }
}
