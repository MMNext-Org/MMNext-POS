using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using MySqlConnector;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// Retries an operation a few times when it fails with a transient
    /// database-connection error (server still starting, pooled connection
    /// reset race, brief network drop). Non-transient errors (bad SQL,
    /// schema drift, auth failure surfaced as a normal result) are not
    /// retried. Between attempts all MySQL connection pools are cleared so
    /// a poisoned pooled session cannot fail every retry.
    /// </summary>
    public static class TransientConnectionRetry
    {
        public const int DefaultMaxAttempts = 3;

        public static async Task ExecuteAsync(
            Func<CancellationToken, Task> operation,
            int maxAttempts = DefaultMaxAttempts,
            Func<int, TimeSpan>? delayForAttempt = null,
            Action<int, Exception>? onRetry = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(operation);
            if (maxAttempts < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxAttempts));
            }

            delayForAttempt ??= attempt => TimeSpan.FromSeconds(attempt);

            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await operation(cancellationToken).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (attempt < maxAttempts && IsTransient(ex))
                {
                    onRetry?.Invoke(attempt, ex);

                    // Drop pooled sessions: the failure may be a broken
                    // pooled connection (e.g. SSL reset race) that would
                    // otherwise be handed out again on the next attempt.
                    MySqlConnection.ClearAllPools();

                    var delay = delayForAttempt(attempt);
                    if (delay > TimeSpan.Zero)
                    {
                        await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }

        internal static bool IsTransient(Exception ex)
        {
            return ex switch
            {
                MySqlException => true,
                // Packet sequence desync while resetting a pooled session.
                // MySqlProtocolException derives from InvalidOperationException,
                // not MySqlException, so it needs its own case.
                MySqlProtocolException => true,
                TimeoutException => true,
                IOException => true,
                SocketException => true,
                // SslStream pool-reset race reported at startup:
                // "This method may not be called when another read
                // operation is pending."
                NotSupportedException ns when ns.Message.Contains(
                    "another read operation is pending", StringComparison.OrdinalIgnoreCase) => true,
                _ => ex.InnerException != null && IsTransient(ex.InnerException),
            };
        }
    }
}
