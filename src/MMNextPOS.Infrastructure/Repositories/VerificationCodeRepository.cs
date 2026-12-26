using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    /// <summary>
    /// Implementation of <see cref="IVerificationCodeRepository"/> using Dapper and MySQL.
    /// </summary>
    public class VerificationCodeRepository : RepositoryBase, IVerificationCodeRepository
    {
        private const string TableName = "VerificationCodes";

        public VerificationCodeRepository(IUnitOfWork unitOfWork) : base(unitOfWork) { }

        public async Task<string> GenerateCodeAsync(int userId, CancellationToken ct)
        {
            var code = Guid.NewGuid().ToString("N")[..6]; // 6-character alphanumeric
            var createdAt = DateTime.UtcNow;
            var expiresAt = createdAt.AddMinutes(10);

            var sql = $@"
                INSERT INTO {TableName} (TenantId, UserId, Code, CreatedAt, ExpiresAt)
                VALUES (@TenantId, @UserId, @Code, @CreatedAt, @ExpiresAt)";

            await _unitOfWork.Connection.ExecuteAsync(sql, new
            {
                TenantId = TenantContext.CurrentTenantIdValue,
                UserId = userId,
                Code = code,
                CreatedAt = createdAt,
                ExpiresAt = expiresAt
            }, transaction: _unitOfWork.Transaction);

            return code;
        }

        public async Task<bool> ValidateCodeAsync(int userId, string code, CancellationToken ct)
        {
            var sql = $@"
                SELECT 1
                FROM {TableName}
                WHERE TenantId = @TenantId
                  AND UserId = @UserId
                  AND Code = @Code
                  AND ExpiresAt > @Now";

            var parameters = new { TenantId = TenantContext.CurrentTenantIdValue, userId, code, Now = DateTime.UtcNow };
            var result = await _unitOfWork.Connection
                .ExecuteScalarAsync<int?>(sql, parameters, transaction: _unitOfWork.Transaction);
            return result.HasValue && result.Value > 0;
        }

        // Expired-code cleanup is intentionally cross-tenant (housekeeping only).
        public async Task DeleteExpiredAsync(CancellationToken ct)
        {
            var sql = $@"
                DELETE FROM {TableName}
                WHERE ExpiresAt < @Now";

            var parameters = new { Now = DateTime.UtcNow };
            await _unitOfWork.Connection.ExecuteAsync(sql, parameters, transaction: _unitOfWork.Transaction);
        }
    }
}
