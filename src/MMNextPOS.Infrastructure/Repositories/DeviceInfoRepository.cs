using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class DeviceInfoRepository : GenericRepository<DeviceInfo>, IDeviceInfoRepository
    {
        public DeviceInfoRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "DeviceInfos")
        {
        }

        public async Task<DeviceInfo?> GetByFingerprintAsync(string fingerprint, CancellationToken cancellationToken = default)
        {
            const string sql = "SELECT * FROM DeviceInfos WHERE DeviceFingerprint = @Fingerprint AND IsDeleted = 0 AND TenantId = @TenantId LIMIT 1";
            return await Connection.QueryFirstOrDefaultAsync<DeviceInfo>(
                new CommandDefinition(sql, new { Fingerprint = fingerprint, TenantId = TenantContext.CurrentTenantIdValue }, Transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }

        public async Task<int> CountActiveAsync(CancellationToken cancellationToken = default)
        {
            const string sql = "SELECT COUNT(*) FROM DeviceInfos WHERE IsActive = 1 AND IsDeleted = 0 AND TenantId = @TenantId";
            return await Connection.ExecuteScalarAsync<int>(
                new CommandDefinition(sql, new { TenantId = TenantContext.CurrentTenantIdValue }, Transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }
    }
}
