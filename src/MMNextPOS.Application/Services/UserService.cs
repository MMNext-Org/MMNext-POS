using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using BCryptNet = BCrypt.Net.BCrypt;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;

namespace MMNextPOS.Application.Services
{
    public class UserService : IUserService
    {
        private readonly IUserRepository _repo;
        private readonly IUserRoleRepository _userRoleRepo;
        private readonly IRoleRepository _roleRepo;
        private readonly IVerificationCodeRepository _verificationCodeRepo;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IPasswordHashingService _passwordHasher;

        public UserService(
            IUserRepository repo,
            IUserRoleRepository userRoleRepo,
                    IRoleRepository roleRepo,
                    IVerificationCodeRepository verificationCodeRepo,
                    IPasswordHashingService passwordHasher,
                    IUnitOfWork unitOfWork)
        {
            _repo = repo ?? throw new ArgumentNullException(nameof(repo));
            _userRoleRepo = userRoleRepo ?? throw new ArgumentNullException(nameof(userRoleRepo));
            _roleRepo = roleRepo ?? throw new ArgumentNullException(nameof(roleRepo));
            _verificationCodeRepo = verificationCodeRepo ?? throw new ArgumentNullException(nameof(verificationCodeRepo));
            _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
            _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        }

        public Task<User> AddAsync(User user, CancellationToken cancellationToken = default)
            => _repo.AddAsync(user, cancellationToken);

        public Task DeleteAsync(int id, CancellationToken cancellationToken = default)
            => _repo.DeleteAsync(id, cancellationToken);

        public Task<IReadOnlyList<User>> GetAllAsync(CancellationToken cancellationToken = default)
            => _repo.GetAllAsync(cancellationToken);

        public Task<User?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
            => _repo.GetByIdAsync(id, cancellationToken);

        public Task UpdateAsync(User user, CancellationToken cancellationToken = default)
            => _repo.UpdateAsync(user, cancellationToken);

        public async Task<User?> AuthenticateAsync(string username, string password, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(password))
                return null;

            var user = await _repo.GetByUsernameAsync(username, cancellationToken).ConfigureAwait(false);

            if (user == null || !user.IsActive ||
                !string.Equals(user.Username, username, StringComparison.OrdinalIgnoreCase))
                return null;

            // Verify password using BCrypt
            bool passwordValid = false;
            try
            {
                passwordValid = _passwordHasher.VerifyPassword(password, user.PasswordHash);
            }
            catch
            {
                // Hash format invalid or other verification error
                passwordValid = false;
            }

            if (!passwordValid)
                return null;

            // Update last login timestamp
            user.LastLoginAt = DateTime.UtcNow;
            await _repo.UpdateAsync(user, cancellationToken);

            return user;
        }

        public async Task<IReadOnlyList<Role>> GetUserRolesAsync(int userId, CancellationToken cancellationToken = default)
        {
            var userRoles = await _userRoleRepo.GetAllAsync(cancellationToken);
            var roleIds = userRoles.Where(ur => ur.UserId == userId).Select(ur => ur.RoleId).ToList();

            if (!roleIds.Any())
                return Array.Empty<Role>();

            var roles = await _roleRepo.GetAllAsync(cancellationToken);
            return roles.Where(r => roleIds.Contains(r.Id) && r.IsActive && !r.IsDeleted).ToList();
        }

        public async Task<bool> ChangePasswordAsync(int userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(currentPassword) || string.IsNullOrWhiteSpace(newPassword))
                return false;

            if (!UserPasswordPolicy.MeetsMinimumLength(newPassword))
                throw new ArgumentException(UserPasswordPolicy.MinimumLengthMessage);

            var user = await _repo.GetByIdAsync(userId, cancellationToken);
            if (user == null || !user.IsActive)
                return false;

            // Verify current password
            bool passwordValid = false;
            try
            {
                passwordValid = _passwordHasher.VerifyPassword(currentPassword, user.PasswordHash);
            }
            catch
            {
                passwordValid = false;
            }

            if (!passwordValid)
                return false;

            // Persist the password through the guarded targeted update, never through generic profile writes.
            var passwordHash = _passwordHasher.HashPassword(newPassword);
            return await _repo.UpdatePasswordIfActiveAsync(userId, passwordHash, cancellationToken).ConfigureAwait(false);
        }

        public async Task<bool> ResetPasswordAsync(int userId, string newPassword, string verificationCode, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(newPassword))
                return false;

            if (!UserPasswordPolicy.MeetsMinimumLength(newPassword))
                throw new ArgumentException(UserPasswordPolicy.MinimumLengthMessage);

            await _unitOfWork.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                // Consume the one-time code in the same transaction as the password update.
                if (!await _verificationCodeRepo.ConsumeCodeAsync(userId, verificationCode, cancellationToken).ConfigureAwait(false))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    return false;
                }

                var passwordHash = _passwordHasher.HashPassword(newPassword);
                if (!await _repo.UpdatePasswordIfActiveAsync(userId, passwordHash, cancellationToken).ConfigureAwait(false))
                {
                    await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    return false;
                }

                await _unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch (Exception failure)
            {
                await TryRollbackAsync(failure).ConfigureAwait(false);
                throw;
            }
        }

        public async Task<string> GenerateVerificationCodeAsync(int userId, CancellationToken cancellationToken = default)
        {
            return await _verificationCodeRepo.GenerateCodeAsync(userId, cancellationToken);
        }

        private async Task TryRollbackAsync(Exception originalFailure)
        {
            try
            {
                await _unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception rollbackFailure)
            {
                originalFailure.Data["RollbackFailure"] = rollbackFailure;
            }
        }

        private class VerificationCodeEntry
        {
            public string Code { get; }
            public DateTime Expiration { get; }
            public VerificationCodeEntry(string code, DateTime expiration)
            {
                Code = code;
                Expiration = expiration;
            }
        }

        /// <summary>
        /// Hashes a plain-text password using BCrypt.
        /// </summary>
        public static string HashPassword(string password)
        {
            return BCryptNet.HashPassword(password, BCryptNet.GenerateSalt(12));
        }
    }
}
