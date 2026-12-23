using System;
using System.Collections.Generic;
using MySqlConnector;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// Applies safe connection-string defaults without overriding anything the
    /// user explicitly configured.
    ///
    /// Why: MySqlConnector defaults to SslMode=Preferred. Against a local
    /// MySQL server that offers TLS with a self-signed certificate, pooled
    /// connections can fail during pool reset with
    /// "NotSupportedException: This method may not be called when another
    /// read operation is pending" from SslStream (ServerSession
    /// .TryResetConnectionAsync), which crashed app startup. For a local
    /// server TLS buys nothing, so when the user did not specify SslMode we
    /// default local servers to SslMode=None. Remote servers keep the
    /// driver default, and an explicit SslMode is always respected.
    /// </summary>
    public static class MySqlConnectionStringNormalizer
    {
        private static readonly HashSet<string> LocalServers = new(StringComparer.OrdinalIgnoreCase)
        {
            "localhost",
            "127.0.0.1",
            "::1",
            "[::1]",
            ".",
        };

        /// <summary>
        /// Returns the connection string with safe defaults applied.
        /// Invalid connection strings are returned unchanged so the driver
        /// surfaces its own parse error.
        /// </summary>
        public static string Normalize(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return connectionString;
            }

            MySqlConnectionStringBuilder builder;
            try
            {
                builder = new MySqlConnectionStringBuilder(connectionString);
            }
            catch (ArgumentException)
            {
                return connectionString;
            }

            if (!HasExplicitSslMode(connectionString) && IsLocalServer(builder.Server))
            {
                builder.SslMode = MySqlSslMode.None;
            }

            return builder.ConnectionString;
        }

        internal static bool HasExplicitSslMode(string connectionString)
        {
            foreach (var part in connectionString.Split(';'))
            {
                var eq = part.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                var key = part[..eq].Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
                if (key.Equals("SslMode", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("SSLMode", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static bool IsLocalServer(string? server)
        {
            if (string.IsNullOrWhiteSpace(server))
            {
                return true;
            }

            // Server may be a comma-separated failover list; only treat it as
            // local when every entry is local.
            foreach (var entry in server.Split(','))
            {
                if (!LocalServers.Contains(entry.Trim()))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
