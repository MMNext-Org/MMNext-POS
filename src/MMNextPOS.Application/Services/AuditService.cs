using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class AuditService : IAuditService
    {
        private readonly IChangeDateLogRepository _auditRepo;
        private readonly JsonSerializerOptions _jsonOptions;
        private static readonly string[] SensitivePropertySegments =
        {
            "password", "passwd", "pwd", "passphrase", "secret", "credential", "authorization",
            "cookie", "privatekey", "licensekey", "cardnumber", "securitycode", "apikey", "cvv", "cvc"
        };
        private static readonly string[] SensitivePropertyNames =
        {
            "accesskey", "clientsecret", "accesstoken", "authheader", "secretkey",
            "tokenvalue", "tokenhash", "signingkey", "encryptionkey", "passwordhash", "refreshtoken",
            "connectionstring"
        };
        private static readonly string[][] SensitivePropertySegmentComposites =
        {
            new[] { "api", "key" },
            new[] { "private", "key" },
            new[] { "license", "key" },
            new[] { "access", "key" },
            new[] { "signing", "key" },
            new[] { "encryption", "key" },
            new[] { "access", "token" },
            new[] { "token", "value" },
            new[] { "token", "hash" },
            new[] { "connection", "string" },
            new[] { "pass", "phrase" },
            new[] { "auth", "header" },
            new[] { "client", "secret" },
            new[] { "card", "number" },
            new[] { "security", "code" }
        };

        public AuditService(IChangeDateLogRepository auditRepo)
        {
            _auditRepo = auditRepo ?? throw new ArgumentNullException(nameof(auditRepo));
            _jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = false,
                DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
            };
        }

        public async Task LogAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
            int? userId = null, string? userName = null, string? description = null, CancellationToken cancellationToken = default)
        {
            try
            {
                await WriteAsync(entityName, entityId, action, oldValues, newValues, userId, userName, description, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch
            {
                // Preserve best-effort behavior; transaction-critical callers use LogRequiredAsync.
            }
        }

        public Task LogRequiredAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
            int? userId = null, string? userName = null, string? description = null, CancellationToken cancellationToken = default)
        {
            return WriteAsync(entityName, entityId, action, oldValues, newValues, userId, userName, description, cancellationToken);
        }

        private async Task WriteAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
            int? userId, string? userName, string? description, CancellationToken cancellationToken)
        {
            var log = new ChangeDateLog
            {
                EntityName = entityName,
                EntityId = entityId,
                Action = action,
                OldValues = SerializeAuditValues(oldValues),
                NewValues = SerializeAuditValues(newValues),
                ChangedByUserId = userId,
                ChangedByUserName = userName,
                Description = CredentialTextSanitizer.Sanitize(description),
                IpAddress = GetLocalIpAddress()
            };

            await _auditRepo.AddAsync(log, cancellationToken).ConfigureAwait(false);
        }

        private string? SerializeAuditValues(object? values)
        {
            if (values is null)
            {
                return null;
            }

            var node = JsonSerializer.SerializeToNode(values, _jsonOptions);
            RedactSensitiveProperties(node);
            return node?.ToJsonString(_jsonOptions);
        }

        private static void RedactSensitiveProperties(JsonNode? node)
        {
            if (node is JsonObject properties)
            {
                foreach (var property in properties.ToArray())
                {
                    if (IsSensitivePropertyName(property.Key))
                    {
                        properties[property.Key] = JsonValue.Create("[REDACTED]");
                    }
                    else if (IsFreeTextAuditPropertyName(property.Key)
                        && property.Value is JsonValue stringValue
                        && stringValue.TryGetValue<string>(out var text))
                    {
                        properties[property.Key] = JsonValue.Create(CredentialTextSanitizer.Sanitize(text));
                    }
                    else
                    {
                        RedactSensitiveProperties(property.Value);
                    }
                }

                return;
            }

            if (node is JsonArray values)
            {
                foreach (var value in values)
                {
                    RedactSensitiveProperties(value);
                }
            }
        }

        private static bool IsFreeTextAuditPropertyName(string propertyName)
        {
            return string.Equals(propertyName, "Description", StringComparison.OrdinalIgnoreCase)
                || string.Equals(propertyName, "ErrorMessage", StringComparison.OrdinalIgnoreCase)
                || string.Equals(propertyName, "LogOutput", StringComparison.OrdinalIgnoreCase)
                || string.Equals(propertyName, "LastErrorMessage", StringComparison.OrdinalIgnoreCase)
                || string.Equals(propertyName, "Error", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSensitivePropertyName(string propertyName)
        {
            var normalizedName = Regex.Replace(propertyName, @"[^A-Za-z0-9]", string.Empty)
                .ToLowerInvariant();
            if (SensitivePropertyNames.Contains(normalizedName, StringComparer.Ordinal))
            {
                return true;
            }

            var segments = Regex.Split(
                    propertyName,
                    @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])|[^A-Za-z0-9]+")
                .Where(segment => segment.Length > 0)
                .Select(segment => segment.ToLowerInvariant())
                .ToArray();

            if (segments.Any(segment => SensitivePropertySegments.Contains(segment, StringComparer.Ordinal)))
            {
                return true;
            }

            if (segments.Length > 0 && segments[^1] == "token")
            {
                return true;
            }

            return SensitivePropertySegmentComposites.Any(composite =>
                segments.Length >= composite.Length
                && Enumerable.Range(0, segments.Length - composite.Length + 1)
                    .Any(start => composite.SequenceEqual(segments.Skip(start).Take(composite.Length), StringComparer.Ordinal)));
        }

        private static string GetLocalIpAddress()
        {
            try
            {
                var host = System.Net.Dns.GetHostEntry(System.Net.Dns.GetHostName());
                foreach (var ip in host.AddressList)
                {
                    if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        return ip.ToString();
                    }
                }
            }
            catch { }
            return "Unknown";
        }
    }
}
