using System;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Infrastructure;
using MySqlConnector;

namespace MMNextPOS.Application.Tests
{
    public class ConnectionStringNormalizerTests
    {
        [Theory]
        [InlineData("Server=localhost;Database=mmnextpos;User ID=root;Password=x")]
        [InlineData("Server=127.0.0.1;Database=mmnextpos;User ID=root;Password=x")]
        [InlineData("Server=::1;Database=mmnextpos;User ID=root;Password=x")]
        public void Normalize_LocalServerWithoutSslMode_DefaultsToNone(string connectionString)
        {
            var normalized = MySqlConnectionStringNormalizer.Normalize(connectionString);

            var builder = new MySqlConnectionStringBuilder(normalized);
            Assert.Equal(MySqlSslMode.None, builder.SslMode);
            Assert.Equal("mmnextpos", builder.Database);
        }

        [Fact]
        public void Normalize_ExplicitSslMode_IsRespected()
        {
            var normalized = MySqlConnectionStringNormalizer.Normalize(
                "Server=localhost;Database=mmnextpos;User ID=root;Password=x;SslMode=Required");

            var builder = new MySqlConnectionStringBuilder(normalized);
            Assert.Equal(MySqlSslMode.Required, builder.SslMode);
        }

        [Fact]
        public void Normalize_RemoteServer_KeepsDriverDefault()
        {
            var normalized = MySqlConnectionStringNormalizer.Normalize(
                "Server=db.example.com;Database=mmnextpos;User ID=root;Password=x");

            var builder = new MySqlConnectionStringBuilder(normalized);
            Assert.Equal(MySqlSslMode.Preferred, builder.SslMode);
        }

        [Fact]
        public void Normalize_Empty_ReturnedUnchanged()
        {
            Assert.Equal(string.Empty, MySqlConnectionStringNormalizer.Normalize(string.Empty));
        }
    }

    public class TransientConnectionRetryTests
    {
        [Fact]
        public async Task ExecuteAsync_TransientFailure_RetriesUntilSuccess()
        {
            var attempts = 0;

            await TransientConnectionRetry.ExecuteAsync(
                _ =>
                {
                    attempts++;
                    if (attempts < 3)
                    {
                        throw new NotSupportedException(
                            "This method may not be called when another read operation is pending.");
                    }

                    return Task.CompletedTask;
                },
                delayForAttempt: _ => TimeSpan.Zero);

            Assert.Equal(3, attempts);
        }

        [Fact]
        public async Task ExecuteAsync_NonTransientFailure_DoesNotRetry()
        {
            var attempts = 0;

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                TransientConnectionRetry.ExecuteAsync(
                    _ =>
                    {
                        attempts++;
                        throw new InvalidOperationException("schema drift");
                    },
                    delayForAttempt: _ => TimeSpan.Zero));

            Assert.Equal(1, attempts);
        }

        [Fact]
        public async Task ExecuteAsync_TransientFailure_GivesUpAfterMaxAttempts()
        {
            var attempts = 0;

            await Assert.ThrowsAsync<TimeoutException>(() =>
                TransientConnectionRetry.ExecuteAsync(
                    _ =>
                    {
                        attempts++;
                        throw new TimeoutException();
                    },
                    maxAttempts: 3,
                    delayForAttempt: _ => TimeSpan.Zero));

            Assert.Equal(3, attempts);
        }
    }
}
