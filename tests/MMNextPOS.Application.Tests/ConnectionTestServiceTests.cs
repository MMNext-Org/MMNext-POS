using System;
using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Moq;
using Moq.Protected;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    /// <summary>
    /// Unit tests for ConnectionTestService.
    /// </summary>
    public class ConnectionTestServiceTests
    {
        [Fact]
        public async Task TestConnectionAsync_InvalidString_ReturnsFailure()
        {
            // Arrange
            var service = CreateService("Invalid connection string");

            // Act
            var result = await service.TestConnectionAsync();

            // Assert
            Assert.False(result.Success);
            Assert.NotNull(result.ErrorMessage);
        }

        [Fact]
        public async Task TestConnectionAsync_EmptyString_ReturnsFailure()
        {
            // Arrange
            var service = CreateService(string.Empty);

            // Act
            var result = await service.TestConnectionAsync();

            // Assert
            Assert.False(result.Success);
            Assert.True(result.LatencyMs > 0); // Time is always measured
        }

        [Fact]
        public async Task TestConnectionAsync_FailedConnection_RedactsCredentialsFromAuditDescriptionAndError()
        {
            const string rawError = "Unable to open Server=db.internal;User ID=audit-user;Password=audit-password retry later; URI mysql://uri-user:uri-password@db.internal/app; Authorization: Bearer audit-bearer-token; diagnostic context retained";
            const string redactedError = "Unable to open Server=db.internal;User ID=[REDACTED]";
            ChangeDateLog? writtenLog = null;
            var auditRepo = new Mock<IChangeDateLogRepository>();
            auditRepo
                .Setup(repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()))
                .Callback<ChangeDateLog, CancellationToken>((log, _) => writtenLog = log)
                .ReturnsAsync((ChangeDateLog log, CancellationToken _) => log);

            var connection = new Mock<DbConnection>();
            connection.Setup(value => value.OpenAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException(rawError));
            var service = new ConnectionTestService(
                "unused",
                new AuditService(auditRepo.Object),
                _ => connection.Object);

            var result = await service.TestConnectionAsync();

            Assert.False(result.Success);
            Assert.Equal(redactedError, result.ErrorMessage);
            Assert.DoesNotContain("diagnostic context retained", result.ErrorMessage, StringComparison.Ordinal);
            Assert.NotNull(writtenLog);
            Assert.Equal($"Connection test failed: {redactedError}", writtenLog!.Description);
            using var newValues = JsonDocument.Parse(writtenLog.NewValues!);
            var newRoot = newValues.RootElement;
            Assert.Equal("Failed", newRoot.GetProperty("Result").GetString());
            Assert.Equal(redactedError, newRoot.GetProperty("Error").GetString());
            foreach (var secret in new[]
            {
                "audit-user", "audit-password", "uri-user", "uri-password", "audit-bearer-token"
            })
            {
                Assert.DoesNotContain(secret, result.ErrorMessage, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, writtenLog.Description, StringComparison.Ordinal);
                Assert.DoesNotContain(secret, writtenLog.NewValues, StringComparison.Ordinal);
            }
            auditRepo.Verify(
                repository => repository.AddAsync(It.IsAny<ChangeDateLog>(), It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GetServerInfoAsync_InvalidString_ThrowsMySqlException()
        {
            // Arrange
            var service = CreateService("Server=localhost;Port=9999;Database=nonexistent;Uid=fake;Pwd=fake;ConnectionTimeout=1");

            // Act & Assert
            var exception = await Assert.ThrowsAsync<MySqlException>(() => service.GetServerInfoAsync());
            Assert.NotNull(exception);
        }

        [Fact]
        public async Task GetServerInfoAsync_ExceptionTextCanBeSanitizedForUi()
        {
            const string rawError = "Failed to read server db.internal; ApiKey=server-api-secret; mysql://db-user:db-password@db.internal/app; Authorization: Bearer server-bearer-token; retry after checking configuration.";
            const string expectedSafeError = "Failed to read server db.internal; ApiKey=[REDACTED]";
            var connection = new Mock<DbConnection>();
            connection.Setup(value => value.OpenAsync(It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException(rawError));
            var service = new ConnectionTestService("unused", new MockAuditService(), _ => connection.Object);

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetServerInfoAsync());
            var safeError = CredentialTextSanitizer.Sanitize(exception.Message);

            Assert.Equal(expectedSafeError, safeError);
            Assert.DoesNotContain("retry after checking configuration", safeError, StringComparison.Ordinal);
            foreach (var secret in new[]
            {
                "server-api-secret", "db-user", "db-password", "server-bearer-token"
            })
            {
                Assert.DoesNotContain(secret, safeError, StringComparison.Ordinal);
            }
        }

        [Fact]
        public async Task GetServerInfoAsync_UsesDatabaseUtcTime()
        {
            var serverTime = new DateTime(2026, 11, 27, 7, 30, 0, DateTimeKind.Unspecified);
            var executedQueries = new List<string>();
            var isOpen = false;
            var connection = new Mock<DbConnection>();
            connection.SetupGet(value => value.Database).Returns("test-database");
            connection.SetupGet(value => value.ServerVersion).Returns("8.0.36");
            connection.SetupGet(value => value.State)
                .Returns(() => isOpen ? ConnectionState.Open : ConnectionState.Closed);
            connection.Setup(value => value.OpenAsync(It.IsAny<CancellationToken>()))
                .Callback(() => isOpen = true)
                .Returns(Task.CompletedTask);
            connection.Setup(value => value.Close()).Callback(() => isOpen = false);
            connection.Protected()
                .Setup<DbCommand>("CreateDbCommand")
                .Returns(() => CreateCommand(executedQueries, serverTime));
            var service = new ConnectionTestService("unused", new MockAuditService(), _ => connection.Object);

            var result = await service.GetServerInfoAsync();

            Assert.Equal(new DateTime(2026, 11, 27, 7, 30, 0, DateTimeKind.Utc), result.ServerTime);
            Assert.Equal(DateTimeKind.Utc, result.ServerTime.Kind);
            Assert.Equal("8.0.36", result.Version);
            Assert.Equal("test-database", result.Database);
            Assert.Equal(8, result.TableCount);
            Assert.Equal(
                new[]
                {
                    "SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLES WHERE TABLE_SCHEMA = DATABASE()",
                    "SELECT UTC_TIMESTAMP(6)"
                },
                executedQueries);
        }

        [Fact]
        public async Task GetTableCountAsync_InvalidString_ThrowsMySqlException()
        {
            // Arrange
            var service = CreateService("Server=localhost;Port=9999;Database=nonexistent;Uid=fake;Pwd=fake;ConnectionTimeout=1");

            // Act & Assert
            await Assert.ThrowsAsync<MySqlException>(() => service.GetTableCountAsync());
        }

        [Fact]
        public async Task GetDatabaseSizeAsync_InvalidString_ThrowsMySqlException()
        {
            // Arrange
            var service = CreateService("Server=localhost;Port=9999;Database=nonexistent;Uid=fake;Pwd=fake;ConnectionTimeout=1");

            // Act & Assert
            await Assert.ThrowsAsync<MySqlException>(() => service.GetDatabaseSizeBytesAsync());
        }

        private static DbCommand CreateCommand(List<string> executedQueries, DateTime serverTime)
        {
            var command = new Mock<DbCommand>();
            command.SetupProperty(value => value.CommandText);
            command.SetupProperty(value => value.CommandTimeout);
            command.SetupProperty(value => value.CommandType);
            command.Setup(value => value.ExecuteScalarAsync(It.IsAny<CancellationToken>()))
                .Callback<CancellationToken>(_ => executedQueries.Add(command.Object.CommandText))
                .Returns((CancellationToken _) => Task.FromResult<object?>(
                    command.Object.CommandText == "SELECT UTC_TIMESTAMP(6)" ? serverTime : 8));
            return command.Object;
        }

        private static IConnectionTestService CreateService(string connectionString)
        {
            return new ConnectionTestService(connectionString, new MockAuditService());
        }

        private class MockAuditService : IAuditService
        {
            public Task LogRequiredAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
                int? userId, string? userName, string? description, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task LogAsync(string entityName, int entityId, string action, object? oldValues, object? newValues,
                int? userId, string? userName, string? description, CancellationToken cancellationToken = default)
                => Task.CompletedTask;
        }
    }
}
