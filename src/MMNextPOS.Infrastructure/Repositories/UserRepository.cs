using System.Reflection;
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

        protected override bool ShouldUpdateProperty(PropertyInfo property)
        {
            return property.Name != nameof(User.PasswordHash) && base.ShouldUpdateProperty(property);
        }

        public async Task<bool> UpdatePasswordIfActiveAsync(int userId, string passwordHash, CancellationToken cancellationToken = default)
        {
            const string sql = @"
UPDATE Users
SET PasswordHash = @PasswordHash
WHERE Id = @UserId
  AND IsActive = 1
  AND IsDeleted = 0";

            var command = new CommandDefinition(
                sql,
                new { UserId = userId, PasswordHash = passwordHash },
                transaction: Transaction,
                cancellationToken: cancellationToken);
            var affectedRows = await Connection.ExecuteAsync(command).ConfigureAwait(false);
            return affectedRows == 1;
        }

        public async Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default)
        {
            const string sql = @"
SELECT *
FROM Users
WHERE IsDeleted = 0
  AND LOWER(Username) = LOWER(@Username)
ORDER BY Id
LIMIT 1";

            var command = new CommandDefinition(
                sql,
                new { Username = username },
                transaction: Transaction,
                cancellationToken: cancellationToken);

            return await Connection.QuerySingleOrDefaultAsync<User>(command).ConfigureAwait(false);
        }
    }
}
