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

            // Insert sale details using the now-populated sale.Id
            const string detailSql = @"INSERT INTO SaleDetails (SaleId, ProductId, Quantity, UnitPrice, DiscountAmount, TaxAmount, LineTotal, DiscountPercentage) VALUES (@SaleId, @ProductId, @Quantity, @UnitPrice, @DiscountAmount, @TaxAmount, @LineTotal, @DiscountPercentage);
                                           SELECT LAST_INSERT_ID();";

            foreach (var detail in details)
            {
                detail.SaleId = sale.Id;
                var detailId = await Connection.ExecuteScalarAsync<long>(detailSql, detail, Transaction).ConfigureAwait(false);
                detail.Id = (int)detailId;
            }

            return sale;
        }

        public async Task<Sale?> GetByRequestKeyAsync(string requestKey, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT s.*, c.Name AS CustomerName
FROM Sales s
LEFT JOIN Customers c ON c.Id = s.CustomerId
WHERE s.RequestKey = @RequestKey
LIMIT 1";
            return await Connection.QuerySingleOrDefaultAsync<Sale>(new CommandDefinition(
                sql,
                new { RequestKey = requestKey },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task SaveReceiptTextAsync(int saleId, string receiptText, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
            {
                throw new InvalidOperationException("Receipt text must be stored in the active sale transaction.");
            }

            const string sql = "UPDATE Sales SET ReceiptText = @ReceiptText WHERE Id = @SaleId";
            await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { SaleId = saleId, ReceiptText = receiptText },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public async Task AddDetailAsync(SaleDetail detail, CancellationToken cancellationToken = default)
        {
            const string sql = @"INSERT INTO SaleDetails (SaleId, ProductId, Quantity, UnitPrice, DiscountAmount, TaxAmount, LineTotal, DiscountPercentage) VALUES (@SaleId, @ProductId, @Quantity, @UnitPrice, @DiscountAmount, @TaxAmount, @LineTotal, @DiscountPercentage);
                                 SELECT LAST_INSERT_ID();";
            var id = await Connection.ExecuteScalarAsync<long>(sql, detail, Transaction).ConfigureAwait(false);
            detail.Id = (int)id;
        }

        public Task<IReadOnlyList<Sale>> GetRecentAsync(int count = 20, CancellationToken cancellationToken = default)
        {
            return GetRecentAsync(count, locationId: null, cancellationToken: cancellationToken);
        }

        public async Task<IReadOnlyList<Sale>> GetRecentAsync(int count, int? locationId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (count <= 0)
            {
                return new List<Sale>();
            }

            const string sql = @"SELECT s.*, c.Name AS CustomerName
                                    FROM Sales s
                                    LEFT JOIN Customers c ON s.CustomerId = c.Id
                                    WHERE s.IsDeleted = 0
                                      AND s.Status IN ('Completed', 'PartiallyReturned', 'Returned')
                                      AND (@LocationId IS NULL OR s.LocationId = @LocationId)
                                    ORDER BY s.SaleDate DESC, s.Id DESC
                                    LIMIT @Count";
            var result = await Connection.QueryAsync<Sale>(new CommandDefinition(
                sql,
                new { Count = count, LocationId = locationId },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return result.AsList();
        }

        /// <summary>
        /// Gets net product quantities for posted sales in a UTC half-open date range.
        /// Completed returns are subtracted from their original sale lines, including returns posted later.
        /// </summary>
        public async Task<IReadOnlyList<TopProductSummary>> GetTopSellingProductsAsync(
            System.DateTime fromDateInclusiveUtc,
            System.DateTime toDateExclusiveUtc,
            int? locationId,
            int maxRecords,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (maxRecords <= 0)
            {
                return new List<TopProductSummary>();
            }

            if (toDateExclusiveUtc <= fromDateInclusiveUtc)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(toDateExclusiveUtc),
                    "The exclusive end date must be later than the inclusive start date.");
            }

            const string sql = @"WITH EligibleSaleLines AS (
    SELECT sd.Id AS SaleDetailId, sd.SaleId, sd.ProductId, sd.Quantity
    FROM SaleDetails sd
    INNER JOIN Sales s ON s.Id = sd.SaleId
    WHERE sd.IsDeleted = 0
      AND s.IsDeleted = 0
      AND s.SaleDate >= @FromDateInclusiveUtc
      AND s.SaleDate < @ToDateExclusiveUtc
      AND s.Status IN ('Completed', 'PartiallyReturned', 'Returned')
      AND (@LocationId IS NULL OR s.LocationId = @LocationId)
),
CompletedReturnQuantities AS (
    SELECT srd.SaleDetailId, SUM(srd.Quantity) AS ReturnedQuantity
    FROM SalesReturnDetails srd
    INNER JOIN SalesReturns sr ON sr.Id = srd.SalesReturnId
    INNER JOIN EligibleSaleLines eligible
        ON eligible.SaleDetailId = srd.SaleDetailId
       AND eligible.SaleId = sr.SaleId
       AND eligible.ProductId = srd.ProductId
    WHERE srd.IsDeleted = 0
      AND sr.IsDeleted = 0
      AND sr.Status = 'Completed'
    GROUP BY srd.SaleDetailId
)
SELECT eligible.ProductId,
       COALESCE(p.Name, CONCAT('Product #', eligible.ProductId)) AS ProductName,
       SUM(GREATEST(eligible.Quantity - COALESCE(returned.ReturnedQuantity, 0), 0)) AS QuantitySold
FROM EligibleSaleLines eligible
LEFT JOIN CompletedReturnQuantities returned ON returned.SaleDetailId = eligible.SaleDetailId
LEFT JOIN Products p ON p.Id = eligible.ProductId
GROUP BY eligible.ProductId, p.Name
HAVING SUM(GREATEST(eligible.Quantity - COALESCE(returned.ReturnedQuantity, 0), 0)) > 0
ORDER BY QuantitySold DESC, ProductName ASC, eligible.ProductId ASC
LIMIT @MaxRecords";
            var command = new CommandDefinition(
                sql,
                new
                {
                    FromDateInclusiveUtc = fromDateInclusiveUtc,
                    ToDateExclusiveUtc = toDateExclusiveUtc,
                    LocationId = locationId,
                    MaxRecords = maxRecords
                },
                transaction: Transaction,
                cancellationToken: cancellationToken);
            var results = await Connection.QueryAsync<TopProductSummary>(command).ConfigureAwait(false);
            return results.AsList();
        }

        public async Task<Sale?> GetByInvoiceNoAsync(string invoiceNo, CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT *
FROM Sales
WHERE InvoiceNo = @InvoiceNo AND IsDeleted = 0
LIMIT 2";
            var matches = (await Connection.QueryAsync<Sale>(new CommandDefinition(
                sql,
                new { InvoiceNo = invoiceNo },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false)).AsList();

            if (matches.Count > 1)
            {
                throw new InvalidOperationException(
                    $"Sales invoice number '{invoiceNo}' is ambiguous: multiple active Sales rows have this number. " +
                    "Resolve duplicate Sales.InvoiceNo values and apply migration 021 before retrying.");
            }

            return matches.Count == 0 ? null : matches[0];
        }

        public async Task<Sale?> GetByIdForUpdateAsync(int id, CancellationToken cancellationToken = default)
        {
            if (Transaction == null)
                throw new InvalidOperationException("A sale row can only be locked inside an active transaction.");

            const string sql = @"SELECT *
FROM Sales
WHERE Id = @Id AND IsDeleted = 0
FOR UPDATE";
            return await Connection.QuerySingleOrDefaultAsync<Sale>(new CommandDefinition(
                sql,
                new { Id = id },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
        }

        public Task<decimal> GetTodayTotalAsync(CancellationToken cancellationToken = default)
        {
            return GetTodayTotalAsync(locationId: null, cancellationToken: cancellationToken);
        }

        public async Task<decimal> GetTodayTotalAsync(int? locationId, CancellationToken cancellationToken = default)
        {
            var today = DateTime.UtcNow.Date;
            const string sql = @"SELECT COALESCE(SUM(s.TotalAmount), 0)
                                 FROM Sales s
                                 WHERE s.IsDeleted = 0
                                   AND s.SaleDate >= @TodayStart
                                   AND s.SaleDate < @TodayEnd
                                   AND s.Status IN ('Completed', 'PartiallyReturned', 'Returned')
                                   AND (@LocationId IS NULL OR s.LocationId = @LocationId)";
            var command = new CommandDefinition(
                sql,
                new { TodayStart = today, TodayEnd = today.AddDays(1), LocationId = locationId },
                transaction: Transaction,
                commandType: CommandType.Text,
                cancellationToken: cancellationToken);
            return await Connection.QuerySingleAsync<decimal>(command).ConfigureAwait(false);
        }

        /// <summary>
        /// Returns non-deleted posted sales in a UTC half-open SaleDate range. The left join
        /// retains customer names for historical sales even when a customer is soft-deleted.
        /// </summary>
        public async Task<IReadOnlyList<Sale>> GetBySaleDateRangeAsync(
            System.DateTime fromDateInclusiveUtc,
            System.DateTime toDateExclusiveUtc,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"SELECT s.*,
                                        CASE
                                            WHEN c.Id IS NULL THEN NULL
                                            WHEN c.IsDeleted <> 0 THEN CONCAT(c.Name, ' (deleted)')
                                            ELSE c.Name
                                        END AS CustomerName
                                 FROM Sales s
                                 LEFT JOIN Customers c ON c.Id = s.CustomerId
                                 WHERE s.IsDeleted = 0
                                   AND s.SaleDate >= @FromDateInclusiveUtc
                                   AND s.SaleDate < @ToDateExclusiveUtc
                                   AND s.Status IN ('Completed', 'PartiallyReturned', 'Returned')
                                 ORDER BY s.SaleDate, s.Id";
            var command = new CommandDefinition(
                sql,
                new { FromDateInclusiveUtc = fromDateInclusiveUtc, ToDateExclusiveUtc = toDateExclusiveUtc },
                transaction: Transaction,
                cancellationToken: cancellationToken);
            var result = await Connection.QueryAsync<Sale>(command).ConfigureAwait(false);
            return result.AsList();
        }

        public async Task<bool> TryTransitionStatusAsync(
            int saleId,
            string? expectedStatus,
            string newStatus,
            CancellationToken cancellationToken = default)
        {
            const string sql = @"
UPDATE Sales
SET Status = @NewStatus
WHERE Id = @SaleId
  AND Status <=> @ExpectedStatus
  AND IsDeleted = 0";
            var rowsAffected = await Connection.ExecuteAsync(new CommandDefinition(
                sql,
                new { SaleId = saleId, ExpectedStatus = expectedStatus, NewStatus = newStatus },
                transaction: Transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return rowsAffected == 1;
        }

        // Implement required IRepository methods that may not be fully covered
        // Note: GenericRepository provides AddAsync, UpdateAsync, DeleteAsync, GetByIdAsync, GetAllAsync, GetPageAsync
        // The interface ISaleRepository uses CreateAsync which we map to AddAsync above
    }
}
