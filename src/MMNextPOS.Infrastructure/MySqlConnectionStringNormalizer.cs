using System;
using System.Collections.Generic;
using MySqlConnector;

namespace MMNextPOS.Infrastructure
{
    /// <summary>
    /// Applies safe connection-string defaults without overriding anything the
    /// user explicitly configured.
    ///
    /// Why: MySqlConnector defaults to SslMode=Preferred and Pooling=true.
    /// Against a local MySQL server, pooled connections can fail during pool
    /// reset with SslStream read races or
    /// "MySqlProtocolException: Packet received out-of-order" from
    /// ServerSession.TryResetConnectionAsync, which crashed app startup. For
    /// a local server TLS buys nothing and opening a fresh localhost
    /// connection is cheap, so when the user did not specify them we default
    /// local servers to SslMode=None and Pooling=false. Disabling pooling is
    /// safer than ConnectionReset=false here: it removes the reset path
    /// entirely without letting session state leak between operations.
    /// Remote servers keep the driver defaults, and explicit SslMode or
    /// Pooling settings are always respected.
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

            if (IsLocalServer(builder.Server))
            {
                if (!HasExplicitKey(connectionString, "SslMode"))
                {
                    builder.SslMode = MySqlSslMode.None;
                }

                if (!HasExplicitKey(connectionString, "Pooling"))
                {
                    builder.Pooling = false;
                }
            }

            return builder.ConnectionString;
        }

        internal static bool HasExplicitKey(string connectionString, string expectedKey)
        {
            foreach (var part in connectionString.Split(';'))
            {
                var eq = part.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                var key = part[..eq].Trim().Replace(" ", string.Empty, StringComparison.Ordinal);
                if (key.Equals(expectedKey, StringComparison.OrdinalIgnoreCase))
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
