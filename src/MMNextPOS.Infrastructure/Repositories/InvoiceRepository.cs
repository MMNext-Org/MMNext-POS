using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class InvoiceRepository : GenericRepository<Invoice>, IInvoiceRepository
    {
        public InvoiceRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Invoices")
        {
        }

        /// <inheritdoc />
        public async Task<IReadOnlyList<Invoice>> GetBySaleIdAsync(int saleId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM Invoices WHERE SaleId = @SaleId AND IsDeleted = 0 ORDER BY InvoiceDate DESC";
            var result = await Connection.QueryAsync<Invoice>(new CommandDefinition(
                sql,
                new { SaleId = saleId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<bool> TryApplyPaymentAsync(int invoiceId, decimal amount, CancellationToken cancellationToken = default)
        {
            const string sql = @"UPDATE Invoices
SET Status = CASE WHEN AmountDue <= @Amount THEN 'Paid' ELSE Status END,
    AmountDue = AmountDue - @Amount
WHERE Id = @InvoiceId
  AND IsDeleted = 0
  AND Status = 'Active'
  AND AmountDue >= @Amount
  AND @Amount > 0";
            var affected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { InvoiceId = invoiceId, Amount = amount },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return affected == 1;
        }
    }
}
