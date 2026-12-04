using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class UserPasswordResetTests
    {
        private readonly Mock<IUserRepository> _users = new();
        private readonly Mock<IUserRoleRepository> _userRoles = new();
        private readonly Mock<IRoleRepository> _roles = new();
        private readonly Mock<IVerificationCodeRepository> _verificationCodes = new();
        private readonly Mock<IPasswordHashingService> _passwordHasher = new();
        private readonly Mock<IUnitOfWork> _unitOfWork = new();

        public UserPasswordResetTests()
        {
            _unitOfWork.Setup(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _unitOfWork.Setup(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            _passwordHasher.Setup(hasher => hasher.HashPassword(It.IsAny<string>()))
                .Returns((string password) => BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(4)));
            _passwordHasher.Setup(hasher => hasher.VerifyPassword(It.IsAny<string>(), It.IsAny<string>()))
                .Returns((string password, string hash) => BCrypt.Net.BCrypt.Verify(password, hash));
        }

        [Fact]
        public async Task ChangePasswordAsync_UsesGuardedTargetedPasswordUpdate()
        {
            const int userId = 31;
            string? submittedPasswordHash = null;
            var user = new User
            {
                Id = userId,
                IsActive = true,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("current-password")
            };
            _users.Setup(repository => repository.GetByIdAsync(userId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(user);
            _users.Setup(repository => repository.UpdatePasswordIfActiveAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<int, string, CancellationToken>((_, hash, _) => submittedPasswordHash = hash)
                .ReturnsAsync(true);

            var result = await CreateService().ChangePasswordAsync(userId, "current-password", "new-password");

            Assert.True(result);
            Assert.True(BCrypt.Net.BCrypt.Verify("new-password", submittedPasswordHash!));
            _users.Verify(repository => repository.UpdatePasswordIfActiveAsync(
                userId,
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()), Times.Once);
            _users.Verify(repository => repository.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ResetPasswordAsync_ConsumesCodeAndCommitsGuardedPasswordUpdate()
        {
            const int userId = 31;
            var operations = new List<string>();
            string? submittedPasswordHash = null;
            _verificationCodes.Setup(repository => repository.ConsumeCodeAsync(userId, "RESET1", It.IsAny<CancellationToken>()))
                .Callback<int, string, CancellationToken>((_, _, _) => operations.Add("consume"))
                .ReturnsAsync(true);
            _users.Setup(repository => repository.UpdatePasswordIfActiveAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Callback<int, string, CancellationToken>((_, hash, _) =>
                {
                    operations.Add("update");
                    submittedPasswordHash = hash;
                })
                .ReturnsAsync(true);
            _passwordHasher.Setup(hasher => hasher.HashPassword("new-password"))
                .Callback<string>(_ => operations.Add("hash"))
                .Returns((string password) => BCrypt.Net.BCrypt.HashPassword(password, BCrypt.Net.BCrypt.GenerateSalt(4)));

            var result = await CreateService().ResetPasswordAsync(userId, "new-password", "RESET1");

            Assert.True(result);
            Assert.Equal(new[] { "consume", "hash", "update" }, operations);
            Assert.True(BCrypt.Net.BCrypt.Verify("new-password", submittedPasswordHash!));
            _users.Verify(repository => repository.UpdatePasswordIfActiveAsync(
                userId,
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()), Times.Once);
            _users.Verify(repository => repository.GetByIdAsync(userId, It.IsAny<CancellationToken>()), Times.Never);
            _users.Verify(repository => repository.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Once);
            _unitOfWork.Verify(unit => unit.RollbackAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task ResetPasswordAsync_InvalidCodeRollsBackWithoutUpdatingPassword()
        {
            const int userId = 31;
            _verificationCodes.Setup(repository => repository.ConsumeCodeAsync(userId, "USED01", It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var result = await CreateService().ResetPasswordAsync(userId, "new-password", "USED01");

            Assert.False(result);
            _users.Verify(repository => repository.UpdatePasswordIfActiveAsync(
                It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            _users.Verify(repository => repository.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
            _users.Verify(repository => repository.GetByIdAsync(userId, It.IsAny<CancellationToken>()), Times.Never);
            _passwordHasher.Verify(hasher => hasher.HashPassword(It.IsAny<string>()), Times.Never);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task ResetPasswordAsync_GuardedUpdateRejectsInactiveOrDeletedAccountAndRestoresCode()
        {
            const int userId = 31;
            _verificationCodes.Setup(repository => repository.ConsumeCodeAsync(userId, "RESET1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _users.Setup(repository => repository.UpdatePasswordIfActiveAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);

            var result = await CreateService().ResetPasswordAsync(userId, "new-password", "RESET1");

            Assert.False(result);
            _users.Verify(repository => repository.UpdatePasswordIfActiveAsync(
                userId, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            _users.Verify(repository => repository.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
            _users.Verify(repository => repository.GetByIdAsync(userId, It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        [Fact]
        public async Task ResetPasswordAsync_PasswordUpdateFailureRollsBackCodeConsumption()
        {
            const int userId = 31;
            var updateFailure = new InvalidOperationException("password update failed");
            _verificationCodes.Setup(repository => repository.ConsumeCodeAsync(userId, "RESET1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            _users.Setup(repository => repository.UpdatePasswordIfActiveAsync(userId, It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(updateFailure);

            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
                () => CreateService().ResetPasswordAsync(userId, "new-password", "RESET1"));

            Assert.Same(updateFailure, thrown);
            _unitOfWork.Verify(unit => unit.CommitAsync(It.IsAny<CancellationToken>()), Times.Never);
            _unitOfWork.Verify(unit => unit.RollbackAsync(CancellationToken.None), Times.Once);
        }

        private UserService CreateService()
        {
            return new UserService(
                _users.Object,
                _userRoles.Object,
                _roles.Object,
                _verificationCodes.Object,
                _passwordHasher.Object,
                _unitOfWork.Object);
        }
    }
}
