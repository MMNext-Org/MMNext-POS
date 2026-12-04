using System;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PurchaseRepository : GenericRepository<Purchase>, IPurchaseRepository
    {
        public PurchaseRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Purchases")
        {
        }

        public async Task<Purchase?> GetByInvoiceNoAsync(string invoiceNo, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(invoiceNo);

            const string sql = @"SELECT *
FROM Purchases
WHERE InvoiceNo = @InvoiceNo AND IsDeleted = 0
LIMIT 2";
            var matches = (await Connection.QueryAsync<Purchase>(new CommandDefinition(
                sql,
                new { InvoiceNo = invoiceNo },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false)).AsList();

            if (matches.Count > 1)
            {
                throw new InvalidOperationException(
                    $"Purchase invoice number '{invoiceNo}' is ambiguous: multiple active Purchases rows have this number.");
            }

            return matches.Count == 0 ? null : matches[0];
        }

        public async Task<Purchase?> GetByIdForUpdateAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("A purchase row can only be locked inside an active transaction.");
            }

            const string sql = @"SELECT *
FROM Purchases
WHERE Id = @Id AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<Purchase>(new CommandDefinition(
                sql,
                new { Id = purchaseId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }
    }
}
