using System.Collections.Generic;
using System.Data;
using System.Data.Common;
using System.Threading;
using System.Threading.Tasks;
using Dapper;
using MySqlConnector;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Infrastructure.Repositories
{
    public class SaleRepository : GenericRepository<Sale>, ISaleRepository
    {
        public SaleRepository(IUnitOfWork unitOfWork)
            : base(unitOfWork, "Sales")
        {
        }

        public async Task<Sale> CreateAsync(Sale sale, CancellationToken cancellationToken = default)
        {
            return await AddAsync(sale, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Creates a sale header and its details in a single transaction.
        /// Caller must have called <see cref="IUnitOfWork.BeginTransactionAsync"/> before calling this.
        /// </summary>
        public async Task<Sale> CreateSaleWithDetailsAsync(Sale sale, IEnumerable<SaleDetail> details, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("No active transaction. Call IUnitOfWork.BeginTransactionAsync first.");
            }

            // Insert sale header using GenericRepository to ensure audit fields are handled consistently
            await AddAsync(sale, cancellationToken);

            // Insert sale details using the now-populated sale.Id.
            // All money fields must be persisted: line discount/tax/line total are part of the
            // transaction record and are required for receipts, reports, and tax audit.
            const string detailSql = @"INSERT INTO SaleDetails (TenantId, SaleId, ProductId, Quantity, UnitPrice, DiscountAmount, TaxAmount, LineTotal) VALUES (@TenantId, @SaleId, @ProductId, @Quantity, @UnitPrice, @DiscountAmount, @TaxAmount, @LineTotal);
                                           SELECT LAST_INSERT_ID();";

            foreach (var detail in details)
            {
                detail.SaleId = sale.Id;
                detail.TenantId = TenantContext.CurrentTenantIdValue;
                // Recompute defensively so a caller that bypasses RoundLines cannot persist
                // a stale or zero line total.
                detail.LineTotal = detail.CalculateLineTotal();
                var detailId = await Connection.ExecuteScalarAsync<long>(detailSql, detail, Transaction).ConfigureAwait(false);
                detail.Id = (int)detailId;
            }

            return sale;
        }

        public async Task AddDetailAsync(SaleDetail detail, CancellationToken cancellationToken = default)
        {
            const string sql = @"INSERT INTO SaleDetails (TenantId, SaleId, ProductId, Quantity, UnitPrice, DiscountAmount, TaxAmount, LineTotal) VALUES (@TenantId, @SaleId, @ProductId, @Quantity, @UnitPrice, @DiscountAmount, @TaxAmount, @LineTotal);
                                 SELECT LAST_INSERT_ID();";
            detail.LineTotal = detail.CalculateLineTotal();
            detail.TenantId = TenantContext.CurrentTenantIdValue;
            var id = await Connection.ExecuteScalarAsync<long>(sql, detail, Transaction).ConfigureAwait(false);
            detail.Id = (int)id;
        }

        public async Task<IReadOnlyList<Sale>> GetRecentAsync(int count = 20, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT s.*, c.Name AS CustomerName 
                                    FROM Sales s 
                                    LEFT JOIN Customers c ON s.CustomerId = c.Id 
                                    WHERE s.IsDeleted = 0 AND s.TenantId = @TenantId
                                    ORDER BY s.SaleDate DESC 
                                    LIMIT @Count";
            var result = await Connection.QueryAsync<Sale>(sql, new { Count = count, TenantId = TenantContext.CurrentTenantIdValue }, Transaction).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<decimal> GetTodayTotalAsync(CancellationToken cancellationToken = default)
        {
            var today = DateTime.UtcNow.Date;
            const string sql = @"SELECT COALESCE(SUM(s.TotalAmount), 0) 
                                            FROM Sales s 
                                           WHERE s.IsDeleted = 0 AND s.TenantId = @TenantId 
                                             AND s.SaleDate >= @TodayStart 
                                             AND s.SaleDate < @TodayEnd";
            var result = await Connection.QuerySingleAsync<decimal>(sql, new { TodayStart = today, TodayEnd = today.AddDays(1), TenantId = TenantContext.CurrentTenantIdValue }, Transaction).ConfigureAwait(false);
            return result;
        }

        // Implement required IRepository methods that may not be fully covered
        // Note: GenericRepository provides AddAsync, UpdateAsync, DeleteAsync, GetByIdAsync, GetAllAsync, GetPageAsync
        // The interface ISaleRepository uses CreateAsync which we map to AddAsync above
    }
}
