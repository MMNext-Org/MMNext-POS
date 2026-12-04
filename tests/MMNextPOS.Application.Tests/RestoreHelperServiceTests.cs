using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class RestoreHelperServiceTests
    {
        [Fact]
        public async Task ValidateBackupFileAsync_MalformedArchive_ReturnsInvalid()
        {
            var tempFile = Path.GetTempFileName();
            try
            {
                await File.WriteAllBytesAsync(tempFile, new byte[] { 0x50, 0x4B, 0x03, 0x04 });

                var result = await MMNextPOS.Application.Services.RestoreHelperService.ValidateBackupFileAsync(tempFile);

                Assert.False(result.IsValid);
                Assert.Contains("Invalid backup archive", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
                Assert.Null(result.FilePath);
            }
            finally
            {
                File.Delete(tempFile);
            }
        }

        [Fact]
        public async Task ValidateBackupFileAsync_NonExistentFile_ReturnsInvalid()
        {
            var result = await MMNextPOS.Application.Services.RestoreHelperService.ValidateBackupFileAsync("C:\\nonexistent\\backup.zip");

            Assert.False(result.IsValid);
            Assert.Equal("Backup file does not exist: C:\\nonexistent\\backup.zip", result.ErrorMessage);
        }

        [Fact]
        public async Task ExecuteSqlScriptAsync_RejectsArbitraryScriptBeforeConnecting()
        {
            var result = await MMNextPOS.Application.Services.RestoreHelperService.ExecuteSqlScriptAsync(
                "not a valid connection string",
                "DROP DATABASE production;");

            Assert.False(result.IsSuccess);
            Assert.Equal("Direct SQL restore is disabled; restore only a validated MMNextPOS database backup archive.", result.Message);
            Assert.Equal(0, result.SuccessCount);
            Assert.Equal(0, result.TotalStatements);
        }

        [Fact]
        public async Task ExecuteSqlScriptAsync_CancelledBeforeExecution_ThrowsWithoutConnecting()
        {
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => MMNextPOS.Application.Services.RestoreHelperService.ExecuteSqlScriptAsync(
                    "not a valid connection string",
                    "DROP DATABASE production;",
                    cancellationToken: cancellationSource.Token));
        }

        [Fact]
        public async Task ValidateBackupFileAsync_CancelledBeforeExecution_Throws()
        {
            using var cancellationSource = new CancellationTokenSource();
            cancellationSource.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => MMNextPOS.Application.Services.RestoreHelperService.ValidateBackupFileAsync(
                    "missing.zip",
                    cancellationSource.Token));
        }
    }
}
