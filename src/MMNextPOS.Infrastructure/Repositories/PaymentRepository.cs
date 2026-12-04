using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class PaymentRepository : GenericRepository<Payment>, IPaymentRepository
    {
        public PaymentRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Payments")
        {
        }

        public async Task<IReadOnlyList<Payment>> GetBySaleAsync(int saleId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT *
FROM Payments
WHERE SaleId = @SaleId AND IsDeleted = 0
ORDER BY PaymentDate, Id";
            var payments = await Connection.QueryAsync<Payment>(new CommandDefinition(
                sql,
                new { SaleId = saleId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return payments.AsList();
        }

        public async Task<IReadOnlyList<Payment>> GetByPurchaseAsync(int purchaseId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM Payments
WHERE PurchaseId = @PurchaseId AND IsDeleted = 0
ORDER BY PaymentDate, Id";
            var payments = await Connection.QueryAsync<Payment>(new CommandDefinition(
                sql,
                new { PurchaseId = purchaseId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return payments.AsList();
        }

        public async Task<IReadOnlyList<Payment>> GetByCustomerAsync(int customerId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM Payments
WHERE CustomerId = @CustomerId AND IsDeleted = 0
ORDER BY PaymentDate, Id";
            var payments = await Connection.QueryAsync<Payment>(new CommandDefinition(
                sql,
                new { CustomerId = customerId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return payments.AsList();
        }

        public async Task<IReadOnlyList<Payment>> GetBySupplierAsync(int supplierId, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM Payments
WHERE SupplierId = @SupplierId AND IsDeleted = 0
ORDER BY PaymentDate, Id";
            var payments = await Connection.QueryAsync<Payment>(new CommandDefinition(
                sql,
                new { SupplierId = supplierId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return payments.AsList();
        }

        public async Task<IReadOnlyList<Payment>> GetByDateRangeAsync(DateTime fromDate, DateTime toDate, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT * FROM Payments
WHERE PaymentDate >= @FromDate AND PaymentDate <= @ToDate AND IsDeleted = 0
ORDER BY PaymentDate, Id";
            var payments = await Connection.QueryAsync<Payment>(new CommandDefinition(
                sql,
                new { FromDate = fromDate, ToDate = toDate },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return payments.AsList();
        }

        public async Task<Payment?> GetByIdForUpdateAsync(int paymentId, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new System.InvalidOperationException("A payment row can only be locked inside an active transaction.");

            const string sql = @"SELECT * FROM Payments
WHERE Id = @PaymentId AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<Payment>(new CommandDefinition(
                sql,
                new { PaymentId = paymentId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task<bool> TryTransitionStatusAsync(int paymentId, string expectedStatus, string newStatus, CancellationToken cancellationToken = default)
        {
            const string sql = @"UPDATE Payments
SET Status = @NewStatus
WHERE Id = @PaymentId
  AND IsDeleted = 0
  AND LOWER(Status) = LOWER(@ExpectedStatus)";
            var affected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { PaymentId = paymentId, ExpectedStatus = expectedStatus, NewStatus = newStatus },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return affected == 1;
        }

        public async Task<bool> TryUpdatePendingAsync(Payment payment, CancellationToken cancellationToken = default)
        {
            const string sql = @"UPDATE Payments
SET PaymentNo = @PaymentNo,
    PaymentType = @PaymentType,
    CustomerId = @CustomerId,
    SupplierId = @SupplierId,
    SaleId = @SaleId,
    PurchaseId = @PurchaseId,
    PaymentDate = @PaymentDate,
    Amount = @Amount,
    Method = @Method,
    ReferenceNo = @ReferenceNo,
    BankName = @BankName,
    ChequeNo = @ChequeNo,
    ChequeDate = @ChequeDate,
    Status = @Status,
    ReceivedByUserId = @ReceivedByUserId,
    Notes = @Notes,
    Description = @Description,
    UpdatedBy = @UpdatedBy,
    UpdatedAt = CASE
        WHEN UpdatedAt IS NULL OR UpdatedAt < CURRENT_TIMESTAMP THEN CURRENT_TIMESTAMP
        ELSE DATE_ADD(UpdatedAt, INTERVAL 1 SECOND)
    END,
    IsDeleted = @IsDeleted
WHERE Id = @Id
  AND IsDeleted = 0
  AND LOWER(Status) = 'pending'
  AND UpdatedAt <=> @UpdatedAt";
            var affected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                payment,
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return affected == 1;
        }

        public async Task<bool> TryDeletePendingAsync(int paymentId, CancellationToken cancellationToken = default)
        {
            const string sql = @"UPDATE Payments
SET IsDeleted = 1
WHERE Id = @PaymentId
  AND IsDeleted = 0
  AND LOWER(Status) = 'pending'";
            var affected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { PaymentId = paymentId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return affected == 1;
        }
    }
}
