using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using MySqlConnector;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    public sealed class VerificationCodeRepositoryIntegrationTests
    {
        [DockerAvailableFact]
        public async Task PasswordReset_IsSingleUseTransactionalAndDoesNotReviveConcurrentlyChangedAccounts()
        {
            var fixture = await CreateDisposableFixtureAsync().ConfigureAwait(false);
            try
            {
                await CreateResetSchemaAsync(fixture.ConnectionString).ConfigureAwait(false);
                await using var scope = fixture.ServiceProvider.CreateAsyncScope();
                var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
                var repository = scope.ServiceProvider.GetRequiredService<IVerificationCodeRepository>();

                await unitOfWork.BeginTransactionAsync().ConfigureAwait(false);
                Assert.True(await repository.ConsumeCodeAsync(17, "ROLL01", CancellationToken.None).ConfigureAwait(false));
                await unitOfWork.RollbackAsync().ConfigureAwait(false);
                Assert.True(await repository.ValidateCodeAsync(17, "ROLL01", CancellationToken.None).ConfigureAwait(false));

                await unitOfWork.BeginTransactionAsync().ConfigureAwait(false);
                Assert.True(await repository.ConsumeCodeAsync(17, "ROLL01", CancellationToken.None).ConfigureAwait(false));
                await unitOfWork.CommitAsync().ConfigureAwait(false);
                Assert.False(await repository.ConsumeCodeAsync(17, "ROLL01", CancellationToken.None).ConfigureAwait(false));

                var firstPassword = "first-reset-password";
                var secondPassword = "second-reset-password";
                var concurrentResults = await Task.WhenAll(
                    ResetPasswordInOwnScopeAsync(fixture, 17, firstPassword, "RACE01"),
                    ResetPasswordInOwnScopeAsync(fixture, 17, secondPassword, "RACE01")).ConfigureAwait(false);
                Assert.Single(concurrentResults, succeeded => succeeded);
                Assert.False(await repository.ValidateCodeAsync(17, "RACE01", CancellationToken.None).ConfigureAwait(false));

                var afterConcurrentReset = await ReadUserStateAsync(fixture.ConnectionString, 17).ConfigureAwait(false);
                Assert.True(BCrypt.Net.BCrypt.Verify(firstPassword, afterConcurrentReset.PasswordHash) ^
                    BCrypt.Net.BCrypt.Verify(secondPassword, afterConcurrentReset.PasswordHash));
                Assert.True(afterConcurrentReset.IsActive);
                Assert.False(afterConcurrentReset.IsDeleted);

                await AssertStaleUserEditCannotOverwriteSuccessfulResetAsync(fixture).ConfigureAwait(false);

                Assert.False(await repository.ConsumeCodeAsync(18, "DEACT1", CancellationToken.None).ConfigureAwait(false));
                Assert.False(await repository.ConsumeCodeAsync(17, "OLD001", CancellationToken.None).ConfigureAwait(false));

                await AssertResetRejectedAfterConcurrentAccountChangeAsync(
                    fixture, 17, "DEACT1", isActive: false, isDeleted: false, "deactivation").ConfigureAwait(false);
                await AssertResetRejectedAfterConcurrentAccountChangeAsync(
                    fixture, 18, "DEL001", isActive: true, isDeleted: true, "soft deletion").ConfigureAwait(false);
            }
            finally
            {
                await fixture.DisposeAsync().ConfigureAwait(false);
            }
        }

        private static async Task<bool> ResetPasswordInOwnScopeAsync(
            MySqlContainerFixture fixture,
            int userId,
            string newPassword,
            string code)
        {
            await using var scope = fixture.ServiceProvider.CreateAsyncScope();
            var userService = scope.ServiceProvider.GetRequiredService<IUserService>();
            return await userService.ResetPasswordAsync(userId, newPassword, code, CancellationToken.None).ConfigureAwait(false);
        }

        private static async Task AssertStaleUserEditCannotOverwriteSuccessfulResetAsync(MySqlContainerFixture fixture)
        {
            await using var scope = fixture.ServiceProvider.CreateAsyncScope();
            var userService = scope.ServiceProvider.GetRequiredService<IUserService>();
            var staleUser = await userService.GetByIdAsync(19, CancellationToken.None).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The stale-edit test user was not found.");
            var originalPasswordHash = staleUser.PasswordHash;

            Assert.True(await ResetPasswordInOwnScopeAsync(
                fixture, 19, "password-after-reset", "STALE1").ConfigureAwait(false));

            staleUser.FullName = "Edited from stale user snapshot";
            await userService.UpdateAsync(staleUser, CancellationToken.None).ConfigureAwait(false);

            var afterStaleEdit = await ReadUserStateAsync(fixture.ConnectionString, 19).ConfigureAwait(false);
            Assert.NotEqual(originalPasswordHash, afterStaleEdit.PasswordHash);
            Assert.True(BCrypt.Net.BCrypt.Verify("password-after-reset", afterStaleEdit.PasswordHash));
            Assert.Equal("Edited from stale user snapshot", afterStaleEdit.FullName);
        }

        private static async Task AssertResetRejectedAfterConcurrentAccountChangeAsync(
            MySqlContainerFixture fixture,
            int userId,
            string code,
            bool isActive,
            bool isDeleted,
            string changeDescription)
        {
            var before = await ReadUserStateAsync(fixture.ConnectionString, userId).ConfigureAwait(false);
            await using var blockerConnection = new MySqlConnection(fixture.ConnectionString);
            await blockerConnection.OpenAsync().ConfigureAwait(false);
            await using var blockerTransaction = await blockerConnection.BeginTransactionAsync().ConfigureAwait(false);
            var changedRows = await blockerConnection.ExecuteAsync(new CommandDefinition(
                "UPDATE Users SET IsActive = @IsActive, IsDeleted = @IsDeleted WHERE Id = @UserId",
                new { UserId = userId, IsActive = isActive, IsDeleted = isDeleted },
                transaction: blockerTransaction)).ConfigureAwait(false);
            Assert.Equal(1, changedRows);

            var resetAttempt = ResetPasswordInOwnScopeAsync(fixture, userId, "reset-after-account-change", code);
            var observedUpdateWaiter = false;
            try
            {
                observedUpdateWaiter = await WaitForUserRowLockWaiterAsync(
                    fixture.ConnectionString, userId, TimeSpan.FromSeconds(10)).ConfigureAwait(false);
            }
            finally
            {
                await blockerTransaction.CommitAsync().ConfigureAwait(false);
            }

            var resetSucceeded = await resetAttempt.WaitAsync(TimeSpan.FromSeconds(20)).ConfigureAwait(false);
            Assert.True(observedUpdateWaiter, $"The password update should wait on the {changeDescription} account row.");
            Assert.False(resetSucceeded, $"Password reset must be rejected after concurrent {changeDescription}.");

            var after = await ReadUserStateAsync(fixture.ConnectionString, userId).ConfigureAwait(false);
            Assert.Equal(before.PasswordHash, after.PasswordHash);
            Assert.Equal(isActive, after.IsActive);
            Assert.Equal(isDeleted, after.IsDeleted);

            await using var scope = fixture.ServiceProvider.CreateAsyncScope();
            var repository = scope.ServiceProvider.GetRequiredService<IVerificationCodeRepository>();
            Assert.True(await repository.ValidateCodeAsync(userId, code, CancellationToken.None).ConfigureAwait(false));
        }

        private static async Task<bool> WaitForUserRowLockWaiterAsync(
            string connectionString,
            int userId,
            TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                await using var connection = new MySqlConnection(connectionString);
                await connection.OpenAsync().ConfigureAwait(false);
                var waiters = await connection.ExecuteScalarAsync<int>(new CommandDefinition(@"
SELECT COUNT(DISTINCT THREAD_ID)
FROM performance_schema.data_locks
WHERE OBJECT_SCHEMA = DATABASE()
  AND OBJECT_NAME = 'Users'
  AND INDEX_NAME = 'PRIMARY'
  AND LOCK_TYPE = 'RECORD'
  AND LOCK_STATUS = 'WAITING'
  AND LOCK_DATA = CAST(@UserId AS CHAR)", new { UserId = userId })).ConfigureAwait(false);
                if (waiters > 0)
                    return true;

                await Task.Delay(25).ConfigureAwait(false);
            }

            return false;
        }

        private static async Task<UserState> ReadUserStateAsync(string connectionString, int userId)
        {
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            return await connection.QuerySingleAsync<UserState>(new CommandDefinition(@"
SELECT PasswordHash, FullName, IsActive, IsDeleted
FROM Users
WHERE Id = @UserId", new { UserId = userId })).ConfigureAwait(false);
        }

        private static async Task CreateResetSchemaAsync(string connectionString)
        {
            const string createUsersSql = @"
CREATE TABLE Users (
    Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    Username VARCHAR(100) NOT NULL UNIQUE,
    PasswordHash VARCHAR(300) NOT NULL,
    Email VARCHAR(100) NOT NULL UNIQUE,
    FullName VARCHAR(200) NOT NULL,
    Phone VARCHAR(20) NULL,
    IsActive BOOLEAN DEFAULT 1,
    IsDeleted BOOLEAN DEFAULT 0,
    LastLoginAt DATETIME NULL,
    LocationId INT NULL,
    CompanyId INT NULL,
    CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
    UpdatedAt DATETIME DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    CreatedBy INT NULL,
    UpdatedBy INT NULL
) ENGINE=InnoDB;";
            const string createVerificationCodesSql = @"
CREATE TABLE VerificationCodes (
    Id INT NOT NULL AUTO_INCREMENT PRIMARY KEY,
    UserId INT NOT NULL,
    Code NVARCHAR(6) NOT NULL,
    CreatedAt DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    ExpiresAt DATETIME NOT NULL,
    CONSTRAINT FK_VerificationCodes_Users FOREIGN KEY (UserId) REFERENCES Users(Id) ON DELETE CASCADE
) ENGINE=InnoDB;";
            const string insertUsersSql = @"
INSERT INTO Users (Id, Username, PasswordHash, Email, FullName, IsActive, IsDeleted)
VALUES (@Id, @Username, @PasswordHash, @Email, @FullName, 1, 0);";
            const string insertCodesSql = @"
INSERT INTO VerificationCodes (UserId, Code, CreatedAt, ExpiresAt)
VALUES (@UserId, @Code, @CreatedAt, @ExpiresAt);";

            var now = DateTime.UtcNow;
            await using var connection = new MySqlConnection(connectionString);
            await connection.OpenAsync().ConfigureAwait(false);
            await connection.ExecuteAsync(createUsersSql).ConfigureAwait(false);
            await connection.ExecuteAsync(createVerificationCodesSql).ConfigureAwait(false);
            await connection.ExecuteAsync(insertUsersSql, new[]
            {
                new { Id = 17, Username = "reset-user-17", PasswordHash = "original-password-17", Email = "reset17@test.local", FullName = "Reset User 17" },
                new { Id = 18, Username = "reset-user-18", PasswordHash = "original-password-18", Email = "reset18@test.local", FullName = "Reset User 18" },
                new { Id = 19, Username = "stale-edit-user-19", PasswordHash = "original-password-19", Email = "stale19@test.local", FullName = "Stale Edit User 19" }
            }).ConfigureAwait(false);
            await connection.ExecuteAsync(insertCodesSql, new[]
            {
                new { UserId = 17, Code = "ROLL01", CreatedAt = now, ExpiresAt = now.AddMinutes(10) },
                new { UserId = 17, Code = "RACE01", CreatedAt = now, ExpiresAt = now.AddMinutes(10) },
                new { UserId = 17, Code = "DEACT1", CreatedAt = now, ExpiresAt = now.AddMinutes(10) },
                new { UserId = 18, Code = "DEL001", CreatedAt = now, ExpiresAt = now.AddMinutes(10) },
                new { UserId = 19, Code = "STALE1", CreatedAt = now, ExpiresAt = now.AddMinutes(10) },
                new { UserId = 17, Code = "OLD001", CreatedAt = now.AddMinutes(-11), ExpiresAt = now.AddMinutes(-1) }
            }).ConfigureAwait(false);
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

        private sealed class UserState
        {
            public UserState()
            {
            }

            public string PasswordHash { get; set; } = string.Empty;
            public string FullName { get; set; } = string.Empty;
            public bool IsActive { get; set; }
            public bool IsDeleted { get; set; }
        }
    }
}
