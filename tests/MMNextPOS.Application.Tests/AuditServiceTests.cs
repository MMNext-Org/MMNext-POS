using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class AuditServiceTests
    {
        private readonly Mock<IChangeDateLogRepository> _auditRepoMock = new();

        [Fact]
        public async Task LogRequiredAsync_RepositoryFailure_PropagatesException()
        {
            var expected = new InvalidOperationException("audit DB down");
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(expected);

            var service = new AuditService(_auditRepoMock.Object);

            var actual = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                service.LogRequiredAsync(nameof(Sale), 42, "Create", null, new { SaleId = 42 }));

            Assert.Same(expected, actual);
            _auditRepoMock.Verify(
                repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task LogAsync_RepositoryFailure_RemainsBestEffort()
        {
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("audit DB down"));

            var service = new AuditService(_auditRepoMock.Object);

            await service.LogAsync(nameof(Sale), 42, "Create", null, new { SaleId = 42 });

            _auditRepoMock.Verify(
                repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsReviewedCredentialNameVariantsWithoutHidingBusinessFields()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);

            await service.LogRequiredAsync(
                nameof(Sale),
                43,
                "Update",
                new Dictionary<string, object?>
                {
                    ["Credentials"] = new Dictionary<string, object?>
                    {
                        ["AccessKey"] = "old-access-key-pascal",
                        ["access_key"] = "old-access-key-snake",
                        ["access-key"] = "old-access-key-kebab",
                        ["accesskey"] = "old-access-key-compact",
                        ["clientsecret"] = "old-client-secret-compact",
                        ["accesstoken"] = "old-access-token-compact",
                        ["tokenvalue"] = "old-token-value-compact",
                        ["tokenhash"] = "old-token-hash-compact",
                        ["signingkey"] = "old-signing-key-compact",
                        ["encryptionkey"] = "old-encryption-key-compact",
                        ["passwordhash"] = "old-password-hash-compact",
                        ["refreshtoken"] = "old-refresh-token-compact",
                        ["TokenValue"] = "old-token-value-pascal",
                        ["token_value"] = "old-token-value-snake",
                        ["TokenHash"] = "old-token-hash-pascal",
                        ["SigningKey"] = "old-signing-key-pascal",
                        ["signing_key"] = "old-signing-key-snake",
                        ["EncryptionKey"] = "old-encryption-key-pascal",
                        ["encryption-key"] = "old-encryption-key-kebab",
                        ["Passphrase"] = "old-passphrase",
                        ["PassPhrase"] = "old-pass-phrase-pascal",
                        ["pass_phrase"] = "old-pass-phrase-snake",
                        ["secretkey"] = "old-secret-key-compact",
                        ["ProductKey"] = "old-product-key",
                        ["AuthMode"] = "old-auth-mode",
                        ["TokenExpiry"] = "old-token-expiry"
                    }
                },
                new Dictionary<string, object?>
                {
                    ["Profile"] = new Dictionary<string, object?>
                    {
                        ["Credentials"] = new Dictionary<string, object?>
                        {
                            ["AccessKey"] = "new-access-key-pascal",
                            ["access_key"] = "new-access-key-snake",
                            ["access-key"] = "new-access-key-kebab",
                            ["accesskey"] = "new-access-key-compact",
                            ["clientsecret"] = "new-client-secret-compact",
                            ["accesstoken"] = "new-access-token-compact",
                            ["tokenvalue"] = "new-token-value-compact",
                            ["tokenhash"] = "new-token-hash-compact",
                            ["signingkey"] = "new-signing-key-compact",
                            ["encryptionkey"] = "new-encryption-key-compact",
                            ["passwordhash"] = "new-password-hash-compact",
                            ["refreshtoken"] = "new-refresh-token-compact",
                            ["TokenValue"] = "new-token-value-pascal",
                            ["token_value"] = "new-token-value-snake",
                            ["TokenHash"] = "new-token-hash-pascal",
                            ["SigningKey"] = "new-signing-key-pascal",
                            ["signing_key"] = "new-signing-key-snake",
                            ["EncryptionKey"] = "new-encryption-key-pascal",
                            ["encryption-key"] = "new-encryption-key-kebab",
                            ["Passphrase"] = "new-passphrase",
                            ["PassPhrase"] = "new-pass-phrase-pascal",
                            ["pass_phrase"] = "new-pass-phrase-snake",
                            ["secretkey"] = "new-secret-key-compact",
                            ["ProductKey"] = "new-product-key",
                            ["AuthMode"] = "new-auth-mode",
                            ["TokenExpiry"] = "new-token-expiry"
                        }
                    }
                });

            Assert.NotNull(writtenLog);
            using var oldValues = JsonDocument.Parse(writtenLog!.OldValues!);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var oldCredentials = oldValues.RootElement.GetProperty("Credentials");
            var newCredentials = newValues.RootElement.GetProperty("Profile").GetProperty("Credentials");
            var credentialNames = new[]
            {
                "AccessKey", "access_key", "access-key", "accesskey", "clientsecret", "accesstoken",
                "tokenvalue", "tokenhash", "signingkey", "encryptionkey", "passwordhash", "refreshtoken",
                "TokenValue", "token_value", "TokenHash", "SigningKey", "signing_key",
                "EncryptionKey", "encryption-key", "Passphrase", "PassPhrase", "pass_phrase", "secretkey"
            };

            foreach (var name in credentialNames)
            {
                Assert.Equal("[REDACTED]", oldCredentials.GetProperty(name).GetString());
                Assert.Equal("[REDACTED]", newCredentials.GetProperty(name).GetString());
            }

            Assert.Equal("old-product-key", oldCredentials.GetProperty("ProductKey").GetString());
            Assert.Equal("old-auth-mode", oldCredentials.GetProperty("AuthMode").GetString());
            Assert.Equal("old-token-expiry", oldCredentials.GetProperty("TokenExpiry").GetString());
            Assert.Equal("new-product-key", newCredentials.GetProperty("ProductKey").GetString());
            Assert.Equal("new-auth-mode", newCredentials.GetProperty("AuthMode").GetString());
            Assert.Equal("new-token-expiry", newCredentials.GetProperty("TokenExpiry").GetString());

            foreach (var value in new[]
            {
                "old-access-key-pascal", "old-access-key-snake", "old-access-key-kebab",
                "old-access-key-compact", "old-client-secret-compact", "old-access-token-compact",
                "old-token-value-compact", "old-token-hash-compact", "old-signing-key-compact",
                "old-encryption-key-compact", "old-password-hash-compact", "old-refresh-token-compact",
                "old-token-value-pascal", "old-token-value-snake", "old-token-hash-pascal",
                "old-signing-key-pascal", "old-signing-key-snake", "old-encryption-key-pascal",
                "old-encryption-key-kebab", "old-passphrase", "old-pass-phrase-pascal",
                "old-pass-phrase-snake", "old-secret-key-compact"
            })
            {
                Assert.DoesNotContain(value, writtenLog.OldValues, StringComparison.Ordinal);
            }

            foreach (var value in new[]
            {
                "new-access-key-pascal", "new-access-key-snake", "new-access-key-kebab",
                "new-access-key-compact", "new-client-secret-compact", "new-access-token-compact",
                "new-token-value-compact", "new-token-hash-compact", "new-signing-key-compact",
                "new-encryption-key-compact", "new-password-hash-compact", "new-refresh-token-compact",
                "new-token-value-pascal", "new-token-value-snake", "new-token-hash-pascal",
                "new-signing-key-pascal", "new-signing-key-snake", "new-encryption-key-pascal",
                "new-encryption-key-kebab", "new-passphrase", "new-pass-phrase-pascal",
                "new-pass-phrase-snake", "new-secret-key-compact"
            })
            {
                Assert.DoesNotContain(value, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsBackupAndMigrationConnectionStringsInNestedOldAndNewValues()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);

            await service.LogRequiredAsync(
                "Configuration",
                44,
                "Update",
                new Dictionary<string, object?>
                {
                    ["Settings"] = new Dictionary<string, object?>
                    {
                        ["Backup"] = new BackupSetting
                        {
                            Name = "Old backup",
                            StorageType = "S3",
                            RemoteConnectionString = "old-storage-host;Password=old-storage-secret"
                        },
                        ["Migration"] = new DataMigration
                        {
                            Name = "Old migration",
                            SourceType = "MySQL",
                            TargetType = "PostgreSQL",
                            SourceConnectionString = "old-source-host;Password=old-source-secret",
                            TargetConnectionString = "old-target-host;Password=old-target-secret"
                        }
                    }
                },
                new Dictionary<string, object?>
                {
                    ["Profile"] = new Dictionary<string, object?>
                    {
                        ["Backup"] = new BackupSetting
                        {
                            Name = "New backup",
                            StorageType = "Local",
                            RemoteConnectionString = "new-storage-host;Password=new-storage-secret"
                        },
                        ["Migration"] = new DataMigration
                        {
                            Name = "New migration",
                            SourceType = "MariaDB",
                            TargetType = "PostgreSQL",
                            SourceConnectionString = "new-source-host;Password=new-source-secret",
                            TargetConnectionString = "new-target-host;Password=new-target-secret"
                        }
                    }
                });

            Assert.NotNull(writtenLog);
            using var oldValues = JsonDocument.Parse(writtenLog!.OldValues!);
            var oldSettings = oldValues.RootElement.GetProperty("Settings");
            var oldBackup = oldSettings.GetProperty("Backup");
            Assert.Equal("Old backup", oldBackup.GetProperty("Name").GetString());
            Assert.Equal("S3", oldBackup.GetProperty("StorageType").GetString());
            Assert.Equal("[REDACTED]", oldBackup.GetProperty("RemoteConnectionString").GetString());
            var oldMigration = oldSettings.GetProperty("Migration");
            Assert.Equal("Old migration", oldMigration.GetProperty("Name").GetString());
            Assert.Equal("MySQL", oldMigration.GetProperty("SourceType").GetString());
            Assert.Equal("PostgreSQL", oldMigration.GetProperty("TargetType").GetString());
            Assert.Equal("[REDACTED]", oldMigration.GetProperty("SourceConnectionString").GetString());
            Assert.Equal("[REDACTED]", oldMigration.GetProperty("TargetConnectionString").GetString());

            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var newProfile = newValues.RootElement.GetProperty("Profile");
            var newBackup = newProfile.GetProperty("Backup");
            Assert.Equal("New backup", newBackup.GetProperty("Name").GetString());
            Assert.Equal("Local", newBackup.GetProperty("StorageType").GetString());
            Assert.Equal("[REDACTED]", newBackup.GetProperty("RemoteConnectionString").GetString());
            var newMigration = newProfile.GetProperty("Migration");
            Assert.Equal("New migration", newMigration.GetProperty("Name").GetString());
            Assert.Equal("MariaDB", newMigration.GetProperty("SourceType").GetString());
            Assert.Equal("PostgreSQL", newMigration.GetProperty("TargetType").GetString());
            Assert.Equal("[REDACTED]", newMigration.GetProperty("SourceConnectionString").GetString());
            Assert.Equal("[REDACTED]", newMigration.GetProperty("TargetConnectionString").GetString());

            foreach (var value in new[]
            {
                "old-storage-secret", "old-source-secret", "old-target-secret"
            })
            {
                Assert.DoesNotContain(value, writtenLog.OldValues, StringComparison.Ordinal);
            }

            foreach (var value in new[]
            {
                "new-storage-secret", "new-source-secret", "new-target-secret"
            })
            {
                Assert.DoesNotContain(value, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsApiAccessAndSecretAssignmentsFromDescriptionAndNestedError()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);
            const string description = "Operator note ApiKey=description-api-key; Access_Key=description-access-key; Secret=description-secret; routine diagnostic retained";
            const string error = "Adapter reported API KEY=nested-api-key Access-Key=nested-access-key secret=nested-secret; retry safely";

            await service.LogRequiredAsync(
                nameof(DataMigration),
                46,
                "Update",
                null,
                new { Error = error, SafeDetail = "ordinary diagnostic" },
                description: description);

            Assert.NotNull(writtenLog);
            Assert.Equal(
                "Operator note ApiKey=[REDACTED]",
                writtenLog!.Description);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var newRoot = newValues.RootElement;
            Assert.Equal(
                "Adapter reported API KEY=[REDACTED]",
                newRoot.GetProperty("Error").GetString());
            Assert.Equal("ordinary diagnostic", newRoot.GetProperty("SafeDetail").GetString());

            foreach (var secret in new[]
            {
                "description-api-key", "description-access-key", "description-secret",
                "nested-api-key", "nested-access-key", "nested-secret"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.Description, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsCommonApiAndAuthorizationHeadersPreservingPunctuation()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);
            const string description = "Request X-API-Key: colon-api-secret, retry safely; X-API-Key=equals-api-secret. Next sentence.";
            const string error = "Adapter failure: Authorization: Basic dXNlcjpwYXNz==. Retry with new credentials; Authorization: Bearer eyJhbGciOiJub25lIn0.signature-token, keep the route.";

            await service.LogRequiredAsync(
                nameof(DataMigration),
                47,
                "Update",
                null,
                new { Error = error },
                description: description);

            Assert.NotNull(writtenLog);
            Assert.Equal(
                "Request X-API-Key: [REDACTED], retry safely; X-API-Key=[REDACTED] Next sentence.",
                writtenLog!.Description);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            Assert.Equal(
                "Adapter failure: Authorization: Basic [REDACTED]. Retry with new credentials; Authorization: Bearer [REDACTED], keep the route.",
                newValues.RootElement.GetProperty("Error").GetString());

            foreach (var secret in new[]
            {
                "colon-api-secret", "equals-api-secret", "dXNlcjpwYXNz==",
                "eyJhbGciOiJub25lIn0.signature-token"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.Description, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsRefreshAndIdentityTokenAssignmentsFromFreeText()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);
            const string description = "OAuth response: refresh_token=refresh-secret; retry safely";
            const string error = "Identity response: id_token=id-secret; retry safely";

            await service.LogRequiredAsync(
                nameof(DataMigration),
                49,
                "Update",
                null,
                new { Error = error },
                description: description);

            Assert.NotNull(writtenLog);
            Assert.Equal("OAuth response: refresh_token=[REDACTED]", writtenLog!.Description);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            Assert.Equal(
                "Identity response: id_token=[REDACTED]",
                newValues.RootElement.GetProperty("Error").GetString());
            Assert.DoesNotContain("refresh-secret", writtenLog.Description, StringComparison.Ordinal);
            Assert.DoesNotContain("id-secret", writtenLog.NewValues, StringComparison.Ordinal);
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsConnectionStringCredentialsFromFreeTextAuditSurfaces()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);

            await service.LogRequiredAsync(
                nameof(DataMigration),
                45,
                "Update",
                new Dictionary<string, object?>
                {
                    ["Previous"] = new Dictionary<string, object?>
                    {
                        ["Backup"] = new BackupSetting
                        {
                            Name = "Old backup",
                            LastErrorMessage = "Backup failed: Host=old-backup-db;User ID=old-backup-user;Password=old-backup-password; retry later"
                        },
                        ["Migration"] = new DataMigration
                        {
                            Name = "Old migration",
                            Description = "Migration info: Host=old-description-db;Username=old-description-user;Password=\"old description password\"; schema verified",
                            ErrorMessage = "Connection failed: Server=old-error-db;Uid=old-error-user;Pwd=old-error-password retry allowed after restart",
                            LogOutput = "Opening connection: Host=old-log-db;User ID=old-log-user;Password={old log password}; Authorization=Bearer old-log-token; step=2"
                        }
                    }
                },
                new Dictionary<string, object?>
                {
                    ["Current"] = new Dictionary<string, object?>
                    {
                        ["Backup"] = new BackupSetting
                        {
                            Name = "New backup",
                            LastErrorMessage = "Backup failed: Host=new-backup-db;User ID=new-backup-user;Password=new-backup-password; retry later"
                        },
                        ["Migration"] = new DataMigration
                        {
                            Name = "New migration",
                            Description = "Migration info: Host=new-description-db;Username=new-description-user;Password=\"new description password\"; schema verified",
                            ErrorMessage = "Connection failed: Server=new-error-db;Uid=new-error-user;Pwd=new-error-password retry allowed after restart",
                            LogOutput = "Opening connection: Host=new-log-db;User ID=new-log-user;Password={new log password}; Authorization=Bearer new-log-token; step=2"
                        }
                    }
                },
                description: "Migration request failed: Host=audit-db;User ID=audit-user;Password=audit-description-password; URI mysql://uri-user:uri-secret@audit-db/db; Authorization: Bearer audit-bearer-token; operator note retained");

            Assert.NotNull(writtenLog);
            Assert.Equal(
                "Migration request failed: Host=audit-db;User ID=[REDACTED]",
                writtenLog!.Description);

            using var oldValues = JsonDocument.Parse(writtenLog.OldValues!);
            var oldPrevious = oldValues.RootElement.GetProperty("Previous");
            var oldBackup = oldPrevious.GetProperty("Backup");
            Assert.Equal("Old backup", oldBackup.GetProperty("Name").GetString());
            Assert.Equal(
                "Backup failed: Host=old-backup-db;User ID=[REDACTED]",
                oldBackup.GetProperty("LastErrorMessage").GetString());
            var oldMigration = oldPrevious.GetProperty("Migration");
            Assert.Equal("Old migration", oldMigration.GetProperty("Name").GetString());
            Assert.Equal(
                "Migration info: Host=old-description-db;Username=[REDACTED]",
                oldMigration.GetProperty("Description").GetString());
            Assert.Equal(
                "Connection failed: Server=old-error-db;Uid=[REDACTED]",
                oldMigration.GetProperty("ErrorMessage").GetString());
            Assert.Equal(
                "Opening connection: Host=old-log-db;User ID=[REDACTED]",
                oldMigration.GetProperty("LogOutput").GetString());

            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var newCurrent = newValues.RootElement.GetProperty("Current");
            var newBackup = newCurrent.GetProperty("Backup");
            Assert.Equal("New backup", newBackup.GetProperty("Name").GetString());
            Assert.Equal(
                "Backup failed: Host=new-backup-db;User ID=[REDACTED]",
                newBackup.GetProperty("LastErrorMessage").GetString());
            var newMigration = newCurrent.GetProperty("Migration");
            Assert.Equal("New migration", newMigration.GetProperty("Name").GetString());
            Assert.Equal(
                "Migration info: Host=new-description-db;Username=[REDACTED]",
                newMigration.GetProperty("Description").GetString());
            Assert.Equal(
                "Connection failed: Server=new-error-db;Uid=[REDACTED]",
                newMigration.GetProperty("ErrorMessage").GetString());
            Assert.Equal(
                "Opening connection: Host=new-log-db;User ID=[REDACTED]",
                newMigration.GetProperty("LogOutput").GetString());

            foreach (var secret in new[]
            {
                "audit-user", "audit-description-password", "uri-user", "uri-secret", "audit-bearer-token"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.Description, StringComparison.Ordinal);
            }

            foreach (var secret in new[]
            {
                "old-backup-user", "old-backup-password", "old-description-user", "old description password",
                "old-error-user", "old-error-password", "old-log-user", "old log password", "old-log-token"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.OldValues, StringComparison.Ordinal);
            }

            foreach (var secret in new[]
            {
                "new-backup-user", "new-backup-password", "new-description-user", "new description password",
                "new-error-user", "new-error-password", "new-log-user", "new log password", "new-log-token"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsCredentialLikeFieldsRecursivelyAndPreservesBusinessValues()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);

            await service.LogRequiredAsync(
                nameof(Sale),
                42,
                "Update",
                new Dictionary<string, object?>
                {
                    ["UserName"] = "cashier",
                    ["PasswordHash"] = "old-password-hash",
                    ["AuthHeader"] = "old-auth-header",
                    ["pwd"] = "old-short-password",
                    ["SecretaryName"] = "Secretary Lee",
                    ["Security"] = new Dictionary<string, object?>
                    {
                        ["api_key"] = "old-api-key",
                        ["Entries"] = new object?[]
                        {
                            new Dictionary<string, object?>
                            {
                                ["AccessToken"] = "old-access-token",
                                ["security-code"] = "old-security-code",
                                ["secretary_name"] = "Old Sales Secretary",
                                ["ProductCode"] = "SKU-42"
                            }
                        }
                    }
                },
                new Dictionary<string, object?>
                {
                    ["client-secret"] = "new-client-secret",
                    ["LicenseKey"] = "license-value",
                    ["AUTH_HEADER"] = "new-auth-header",
                    ["PWD"] = "new-short-password",
                    ["SecretaryName"] = "Sales Secretary",
                    ["Amount"] = 125.50m,
                    ["Profile"] = new Dictionary<string, object?>
                    {
                        ["auth_header"] = "nested-auth-header",
                        ["Items"] = new object?[]
                        {
                            new Dictionary<string, object?>
                            {
                                ["api-key"] = "nested-api-key",
                                ["securityCode"] = "nested-security-code",
                                ["pwd"] = "nested-short-password",
                                ["SalesNote"] = "ordinary sales note",
                                ["secretary-name"] = "New Sales Secretary",
                                ["ProductCode"] = "SKU-43"
                            }
                        }
                    }
                });

            Assert.NotNull(writtenLog);
            using var oldValues = JsonDocument.Parse(writtenLog!.OldValues!);
            var oldRoot = oldValues.RootElement;
            Assert.Equal("cashier", oldRoot.GetProperty("UserName").GetString());
            Assert.Equal("[REDACTED]", oldRoot.GetProperty("PasswordHash").GetString());
            Assert.Equal("[REDACTED]", oldRoot.GetProperty("AuthHeader").GetString());
            Assert.Equal("[REDACTED]", oldRoot.GetProperty("pwd").GetString());
            Assert.Equal("Secretary Lee", oldRoot.GetProperty("SecretaryName").GetString());
            Assert.Equal("[REDACTED]", oldRoot.GetProperty("Security").GetProperty("api_key").GetString());
            var oldEntry = oldRoot.GetProperty("Security").GetProperty("Entries")[0];
            Assert.Equal("[REDACTED]", oldEntry.GetProperty("AccessToken").GetString());
            Assert.Equal("[REDACTED]", oldEntry.GetProperty("security-code").GetString());
            Assert.Equal("Old Sales Secretary", oldEntry.GetProperty("secretary_name").GetString());
            Assert.Equal("SKU-42", oldEntry.GetProperty("ProductCode").GetString());

            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var newRoot = newValues.RootElement;
            Assert.Equal("[REDACTED]", newRoot.GetProperty("client-secret").GetString());
            Assert.Equal("[REDACTED]", newRoot.GetProperty("LicenseKey").GetString());
            Assert.Equal("[REDACTED]", newRoot.GetProperty("AUTH_HEADER").GetString());
            Assert.Equal("[REDACTED]", newRoot.GetProperty("PWD").GetString());
            Assert.Equal("Sales Secretary", newRoot.GetProperty("SecretaryName").GetString());
            Assert.Equal(125.50m, newRoot.GetProperty("Amount").GetDecimal());
            var newProfile = newRoot.GetProperty("Profile");
            Assert.Equal("[REDACTED]", newProfile.GetProperty("auth_header").GetString());
            var newItem = newProfile.GetProperty("Items")[0];
            Assert.Equal("[REDACTED]", newItem.GetProperty("api-key").GetString());
            Assert.Equal("[REDACTED]", newItem.GetProperty("securityCode").GetString());
            Assert.Equal("[REDACTED]", newItem.GetProperty("pwd").GetString());
            Assert.Equal("ordinary sales note", newItem.GetProperty("SalesNote").GetString());
            Assert.Equal("New Sales Secretary", newItem.GetProperty("secretary-name").GetString());
            Assert.Equal("SKU-43", newItem.GetProperty("ProductCode").GetString());

            Assert.DoesNotContain("old-password-hash", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("old-auth-header", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("old-short-password", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("old-api-key", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("old-access-token", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("old-security-code", writtenLog.OldValues, StringComparison.Ordinal);
            Assert.DoesNotContain("new-client-secret", writtenLog.NewValues, StringComparison.Ordinal);
            Assert.DoesNotContain("license-value", writtenLog.NewValues, StringComparison.Ordinal);
            Assert.DoesNotContain("new-auth-header", writtenLog.NewValues, StringComparison.Ordinal);
            Assert.DoesNotContain("nested-api-key", writtenLog.NewValues, StringComparison.Ordinal);
            Assert.DoesNotContain("nested-security-code", writtenLog.NewValues, StringComparison.Ordinal);
            Assert.DoesNotContain("nested-short-password", writtenLog.NewValues, StringComparison.Ordinal);
        }

        [Fact]
        public async Task LogRequiredAsync_RedactsCookieHeadersFromDescriptionAndNestedErrorText()
        {
            ChangeDateLog? writtenLog = null;
            _auditRepoMock
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);
            var service = new AuditService(_auditRepoMock.Object);
            const string description = "Request failed\nCookie: session=description-session-secret; refresh=description-refresh-secret\nRetry safely";
            const string error = "Response rejected\nSet-Cookie: session=error-session-secret; Path=/; HttpOnly\nTry again";

            await service.LogRequiredAsync(
                nameof(DataMigration),
                48,
                "Update",
                null,
                new { Error = error },
                description: description);

            Assert.NotNull(writtenLog);
            Assert.Equal("Request failed\nCookie: [REDACTED]\nRetry safely", writtenLog!.Description);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            Assert.Equal(
                "Response rejected\nSet-Cookie: [REDACTED]\nTry again",
                newValues.RootElement.GetProperty("Error").GetString());

            foreach (var secret in new[]
            {
                "description-session-secret", "description-refresh-secret", "error-session-secret"
            })
            {
                Assert.DoesNotContain(secret, writtenLog.Description, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, writtenLog.NewValues, StringComparison.Ordinal);
            }
        }
    }
}
