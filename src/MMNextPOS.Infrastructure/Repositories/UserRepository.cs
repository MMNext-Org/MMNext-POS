using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class UserRepository : GenericRepository<User>, IUserRepository
    {
        public UserRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Users")
        {
        }

        public async Task<User?> GetByUsernameAcrossTenantsAsync(
            string username, CancellationToken cancellationToken = default)
        {
            const string sql = "SELECT * FROM `Users` WHERE `Username` = @Username LIMIT 1";
            return await Connection.QueryFirstOrDefaultAsync<User>(
                new CommandDefinition(sql, new { Username = username },
                    transaction: Transaction, cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }
    }
}
