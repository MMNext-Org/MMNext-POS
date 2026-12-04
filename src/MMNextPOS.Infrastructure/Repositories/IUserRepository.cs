using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface IUserRepository : IRepository<User>
    {
        Task<bool> UpdatePasswordIfActiveAsync(int userId, string passwordHash, CancellationToken cancellationToken = default);

        Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken = default);
    }
}
