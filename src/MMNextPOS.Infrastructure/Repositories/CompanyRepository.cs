using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class CompanyRepository : GenericRepository<Company>, ICompanyRepository
    {
        public CompanyRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Companies")
        {
        }

        public async Task<IReadOnlyList<Company>> GetAllTenantsAsync(
            CancellationToken cancellationToken = default)
        {
            // Deliberately no TenantId filter: this is the super-admin
            // tenant list. Callers must gate it behind super-admin access.
            const string sql = "SELECT * FROM `Companies` WHERE `IsDeleted` = 0 ORDER BY `Id`";
            var rows = await Connection.QueryAsync<Company>(
                new CommandDefinition(sql, transaction: Transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rows.ToList();
        }
    }
}
