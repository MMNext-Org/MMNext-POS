using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public interface ICashShiftRepository : IRepository<CashShift>
    {
        Task<CashShift?> GetOpenShiftAsync(int userId, int? locationId, CancellationToken cancellationToken = default);
    }
    public class CashShiftRepository : GenericRepository<CashShift>, ICashShiftRepository
    {
        public CashShiftRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "CashShifts") { }
        public async Task<CashShift?> GetOpenShiftAsync(int userId, int? locationId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM CashShifts
WHERE TenantId = @TenantId AND UserId = @UserId AND Status = 'Open' AND IsDeleted = 0
  AND ((@LocationId IS NULL AND LocationId IS NULL) OR LocationId = @LocationId)
ORDER BY OpenedAt DESC LIMIT 1";
            return await Connection.QuerySingleOrDefaultAsync<CashShift>(
                new CommandDefinition(sql,
                    new { TenantId = TenantContext.CurrentTenantIdValue, UserId = userId, LocationId = locationId },
                    transaction: Transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }

    public interface ICashMovementRepository : IRepository<CashMovement> { }
    public class CashMovementRepository : GenericRepository<CashMovement>, ICashMovementRepository
    {
        public CashMovementRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "CashMovements") { }
    }

    public interface IStocktakeRepository : IRepository<Stocktake> { }
    public class StocktakeRepository : GenericRepository<Stocktake>, IStocktakeRepository
    {
        public StocktakeRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "Stocktakes") { }
    }

    public interface IStocktakeLineRepository : IRepository<StocktakeLine> { }
    public class StocktakeLineRepository : GenericRepository<StocktakeLine>, IStocktakeLineRepository
    {
        public StocktakeLineRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "StocktakeLines") { }
    }

    public interface ILoyaltyTransactionRepository : IRepository<LoyaltyTransaction> { }
    public class LoyaltyTransactionRepository : GenericRepository<LoyaltyTransaction>, ILoyaltyTransactionRepository
    {
        public LoyaltyTransactionRepository(IUnitOfWork unitOfWork) : base(unitOfWork, "LoyaltyTransactions") { }
    }
}
