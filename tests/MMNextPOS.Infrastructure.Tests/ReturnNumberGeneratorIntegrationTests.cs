using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class DockerAvailableFactAttribute : FactAttribute
    {
        public DockerAvailableFactAttribute()
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MMNEXTPOS_CONNECTION_STRING")))
            {
                Skip = "This integration test uses only a disposable MySQL container, never an external connection.";
                return;
            }

            if (!DockerAvailabilityProbe.IsDaemonAvailable())
            {
                Skip = "Docker is unavailable; the disposable MySQL container regression is skipped at discovery time.";
            }
        }
    }

    internal static class DockerAvailabilityProbe
    {
        public static bool IsDaemonAvailable(string dockerExecutable = "docker")
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = dockerExecutable,
                    Arguments = "info --format {{.ServerVersion}}",
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                }
            };

            try
            {
                if (!process.Start())
                {
                    return false;
                }

                var standardOutput = process.StandardOutput.ReadToEndAsync();
                var standardError = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit((int)TimeSpan.FromSeconds(5).TotalMilliseconds))
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch (InvalidOperationException)
                    {
                        // The probe exited between the timeout and the kill request.
                    }

                    process.WaitForExit();
                    Task.WhenAll(standardOutput, standardError).GetAwaiter().GetResult();
                    return false;
                }

                Task.WhenAll(standardOutput, standardError).GetAwaiter().GetResult();
                return process.ExitCode == 0;
            }
            catch (Win32Exception)
            {
                return false;
            }
        }
    }

    public sealed class ReturnNumberGeneratorIntegrationTests
    {
        private const int ConcurrentReservationCount = 8;

        [DockerAvailableFact]
        public async Task NextAsync_ConcurrentTransactionsForSamePrefix_ReturnsUniqueFormattedNumbers()
        {
            var fixture = await CreateDisposableFixtureAsync();
            try
            {
                await EnsureReturnSequenceTableAsync(fixture.ConnectionString);

                var prefix = $"RET{Guid.NewGuid():N}"[..11].ToUpperInvariant();
                var expectedYear = DateTime.UtcNow.Year;
                var allTransactionsReady = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                var readyCount = 0;

                var reservations = Enumerable.Range(0, ConcurrentReservationCount)
                    .Select(_ => ReserveNumberAsync(
                        fixture.ServiceProvider,
                        prefix,
                        allTransactionsReady,
                        () => Interlocked.Increment(ref readyCount)))
                    .ToArray();

                var numbers = await Task.WhenAll(reservations);

                Assert.Equal(ConcurrentReservationCount, numbers.Length);
                Assert.Equal(ConcurrentReservationCount, numbers.Distinct(StringComparer.Ordinal).Count());

                foreach (var number in numbers)
                {
                    var parts = number.Split('-');
                    Assert.Equal(3, parts.Length);
                    Assert.Equal(prefix, parts[0]);
                    Assert.Equal(expectedYear.ToString("D4", CultureInfo.InvariantCulture), parts[1]);
                    Assert.True(parts[2].Length >= 6);
                    Assert.All(parts[2], character => Assert.True(char.IsAsciiDigit(character)));
                }
            }
            finally
            {
                await fixture.DisposeAsync();
            }
        }

        [Fact]
        public void DockerAvailabilityProbe_MissingExecutable_ReturnsUnavailable()
        {
            var available = DockerAvailabilityProbe.IsDaemonAvailable(
                $"mmnextpos-docker-probe-{Guid.NewGuid():N}");

            Assert.False(available);
        }

        private static async Task<MySqlContainerFixture> CreateDisposableFixtureAsync()
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MMNEXTPOS_CONNECTION_STRING")))
            {
                throw new InvalidOperationException(
                    "External database connections are prohibited for this disposable-container regression.");
            }

            if (!DockerAvailabilityProbe.IsDaemonAvailable())
            {
                throw new InvalidOperationException(
                    "Docker became unavailable after test discovery; the disposable container was not started.");
            }

            var fixture = new MySqlContainerFixture();
            try
            {
                await fixture.InitializeAsync().ConfigureAwait(false);
                return fixture;
            }
            catch
            {
                try
                {
                    await fixture.DisposeAsync().ConfigureAwait(false);
                }
                catch
                {
                    // Preserve the container-startup exception.
                }

                throw;
            }
        }

        private static async Task<string> ReserveNumberAsync(
            IServiceProvider serviceProvider,
            string prefix,
            TaskCompletionSource<bool> allTransactionsReady,
            Func<int> signalTransactionReady)
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var generator = scope.ServiceProvider.GetRequiredService<IReturnNumberGenerator>();

            await unitOfWork.BeginTransactionAsync().ConfigureAwait(false);
            try
            {
                if (signalTransactionReady() == ConcurrentReservationCount)
                {
                    allTransactionsReady.TrySetResult(true);
                }

                await allTransactionsReady.Task.WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
                var number = await generator.NextAsync(prefix).ConfigureAwait(false);
                await unitOfWork.CommitAsync().ConfigureAwait(false);
                return number;
            }
            catch
            {
                await unitOfWork.RollbackAsync().ConfigureAwait(false);
                throw;
            }
        }

        private static async Task EnsureReturnSequenceTableAsync(string connectionString)
        {
            const string sql = @"
CREATE TABLE IF NOT EXISTS ReturnSequences (
    Year INT NOT NULL,
    Prefix VARCHAR(20) NOT NULL,
    LastValue BIGINT NOT NULL DEFAULT 0,
    UpdatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    PRIMARY KEY (Year, Prefix)
) ENGINE=InnoDB;";

            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            await connection.ExecuteAsync(sql).ConfigureAwait(false);
        }
    }
}
