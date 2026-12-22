using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class TenantActivationCodeRepository : GenericRepository<TenantActivationCode>, ITenantActivationCodeRepository
    {
        public TenantActivationCodeRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "TenantActivationCodes")
        {
        }

        public async Task<TenantActivationCode?> GetByCodeHashAsync(string codeHash, CancellationToken cancellationToken = default)
        {
            const string sql = "SELECT * FROM `TenantActivationCodes` WHERE `CodeHash` = @CodeHash AND `IsDeleted` = 0 LIMIT 1";
            return await Connection.QueryFirstOrDefaultAsync<TenantActivationCode>(
                new CommandDefinition(sql, new { CodeHash = codeHash }, transaction: Transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }
    }
}
