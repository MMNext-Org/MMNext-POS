using System;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Xunit;

namespace MMNextPOS.Infrastructure.Tests
{
    [Collection(nameof(MySqlContainerCollection))]
    public class PaymentRepositoryIntegrationTests
    {
        private readonly MySqlContainerFixture _fixture;

        public PaymentRepositoryIntegrationTests(MySqlContainerFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public async Task GetByReferenceAsync_FiltersDeletedAndNonmatchingRowsOrdersDeterministicallyAndReturnsEmptyWhenMissing()
        {
            Assert.NotNull(_fixture.Container);
            await _fixture.ResetDatabaseAsync();
            await _fixture.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync();

            int customerId;
            int otherCustomerId;
            int supplierId;
            int otherSupplierId;
            int firstSaleId;
            int secondSaleId;
            int otherSaleId;
            int firstPurchaseId;
            int secondPurchaseId;
            int otherPurchaseId;
            await using (var connection = new MySqlConnection(_fixture.ConnectionString))
            {
                await connection.OpenAsync();
                customerId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, IsActive, IsDeleted)
VALUES ('PAY-CUST-01', 'Payment Query Customer', 1, 0);
SELECT LAST_INSERT_ID();");
                otherCustomerId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Customers (Code, Name, IsActive, IsDeleted)
VALUES ('PAY-CUST-02', 'Other Payment Query Customer', 1, 0);
SELECT LAST_INSERT_ID();");
                supplierId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Suppliers (Code, Name, IsActive, IsDeleted)
VALUES ('PAY-SUP-01', 'Payment Query Supplier', 1, 0);
SELECT LAST_INSERT_ID();");
                otherSupplierId = await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Suppliers (Code, Name, IsActive, IsDeleted)
VALUES ('PAY-SUP-02', 'Other Payment Query Supplier', 1, 0);
SELECT LAST_INSERT_ID();");

                async Task<int> InsertSaleAsync(string invoiceNo, int saleCustomerId)
                {
                    return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Sales (InvoiceNo, CustomerId, SaleDate, TotalAmount, Status, IsDeleted)
VALUES (@InvoiceNo, @CustomerId, @SaleDate, 10.00, 'Completed', 0);
SELECT LAST_INSERT_ID();", new
                    {
                        InvoiceNo = invoiceNo,
                        CustomerId = saleCustomerId,
                        SaleDate = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc)
                    });
                }

                async Task<int> InsertPurchaseAsync(string invoiceNo, int purchaseSupplierId)
                {
                    return await connection.ExecuteScalarAsync<int>(@"
INSERT INTO Purchases (InvoiceNo, SupplierId, PurchaseDate, TotalAmount, NetAmount, Status, IsDeleted)
VALUES (@InvoiceNo, @SupplierId, @PurchaseDate, 10.00, 10.00, 'Active', 0);
SELECT LAST_INSERT_ID();", new
                    {
                        InvoiceNo = invoiceNo,
                        SupplierId = purchaseSupplierId,
                        PurchaseDate = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc)
                    });
                }

                firstSaleId = await InsertSaleAsync("PAY-QUERY-SALE-FIRST", customerId);
                secondSaleId = await InsertSaleAsync("PAY-QUERY-SALE-SECOND", customerId);
                otherSaleId = await InsertSaleAsync("PAY-QUERY-SALE-OTHER", otherCustomerId);
                firstPurchaseId = await InsertPurchaseAsync("PAY-QUERY-PURCHASE-FIRST", supplierId);
                secondPurchaseId = await InsertPurchaseAsync("PAY-QUERY-PURCHASE-SECOND", supplierId);
                otherPurchaseId = await InsertPurchaseAsync("PAY-QUERY-PURCHASE-OTHER", otherSupplierId);

                async Task InsertPaymentAsync(
                    string paymentNo,
                    string paymentType,
                    int? paymentCustomerId,
                    int? paymentSupplierId,
                    int? saleId,
                    int? purchaseId,
                    DateTime paymentDate,
                    bool isDeleted = false)
                {
                    await connection.ExecuteAsync(@"
INSERT INTO Payments (PaymentNo, PaymentType, CustomerId, SupplierId, SaleId, PurchaseId, PaymentDate, Amount, Method, Status, IsDeleted)
VALUES (@PaymentNo, @PaymentType, @CustomerId, @SupplierId, @SaleId, @PurchaseId, @PaymentDate, 10.00, 'Cash', 'Cleared', @IsDeleted)",
                        new
                        {
                            PaymentNo = paymentNo,
                            PaymentType = paymentType,
                            CustomerId = paymentCustomerId,
                            SupplierId = paymentSupplierId,
                            SaleId = saleId,
                            PurchaseId = purchaseId,
                            PaymentDate = paymentDate,
                            IsDeleted = isDeleted
                        });
                }

                var earlierDate = new DateTime(2026, 1, 1, 9, 0, 0, DateTimeKind.Utc);
                await InsertPaymentAsync("PAY-QUERY-CUSTOMER-SALE-FIRST", "Customer", customerId, null, firstSaleId, null, earlierDate.AddDays(1));
                await InsertPaymentAsync("PAY-QUERY-CUSTOMER-SALE-SECOND", "Customer", customerId, null, firstSaleId, null, earlierDate);
                await InsertPaymentAsync("PAY-QUERY-CUSTOMER-OTHER-SALE", "Customer", customerId, null, secondSaleId, null, earlierDate.AddDays(1));
                await InsertPaymentAsync("PAY-QUERY-CUSTOMER-DELETED", "Customer", customerId, null, firstSaleId, null, earlierDate.AddDays(-1), isDeleted: true);
                await InsertPaymentAsync("PAY-QUERY-OTHER-CUSTOMER", "Customer", otherCustomerId, null, otherSaleId, null, earlierDate);
                await InsertPaymentAsync("PAY-QUERY-SUPPLIER-PURCHASE-FIRST", "Supplier", null, supplierId, null, firstPurchaseId, earlierDate.AddDays(1));
                await InsertPaymentAsync("PAY-QUERY-SUPPLIER-PURCHASE-SECOND", "Supplier", null, supplierId, null, firstPurchaseId, earlierDate);
                await InsertPaymentAsync("PAY-QUERY-SUPPLIER-OTHER-PURCHASE", "Supplier", null, supplierId, null, secondPurchaseId, earlierDate.AddDays(1));
                await InsertPaymentAsync("PAY-QUERY-SUPPLIER-DELETED", "Supplier", null, supplierId, null, firstPurchaseId, earlierDate.AddDays(-1), isDeleted: true);
                await InsertPaymentAsync("PAY-QUERY-OTHER-SUPPLIER", "Supplier", null, otherSupplierId, null, otherPurchaseId, earlierDate);
            }

            using var scope = _fixture.ServiceProvider.CreateScope();
            var repository = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();
            var expectedBySale = new[]
            {
                "PAY-QUERY-CUSTOMER-SALE-SECOND",
                "PAY-QUERY-CUSTOMER-SALE-FIRST"
            };
            var expectedByPurchase = new[]
            {
                "PAY-QUERY-SUPPLIER-PURCHASE-SECOND",
                "PAY-QUERY-SUPPLIER-PURCHASE-FIRST"
            };
            var expectedByCustomer = new[]
            {
                "PAY-QUERY-CUSTOMER-SALE-SECOND",
                "PAY-QUERY-CUSTOMER-SALE-FIRST",
                "PAY-QUERY-CUSTOMER-OTHER-SALE"
            };
            var expectedBySupplier = new[]
            {
                "PAY-QUERY-SUPPLIER-PURCHASE-SECOND",
                "PAY-QUERY-SUPPLIER-PURCHASE-FIRST",
                "PAY-QUERY-SUPPLIER-OTHER-PURCHASE"
            };

            var bySale = await repository.GetBySaleAsync(firstSaleId);
            var byPurchase = await repository.GetByPurchaseAsync(firstPurchaseId);
            var byCustomer = await repository.GetByCustomerAsync(customerId);
            var bySupplier = await repository.GetBySupplierAsync(supplierId);

            Assert.Equal(expectedBySale, bySale.Select(payment => payment.PaymentNo));
            Assert.Equal(expectedByPurchase, byPurchase.Select(payment => payment.PaymentNo));
            Assert.Equal(expectedByCustomer, byCustomer.Select(payment => payment.PaymentNo));
            Assert.Equal(expectedBySupplier, bySupplier.Select(payment => payment.PaymentNo));
            Assert.Empty(await repository.GetBySaleAsync(999));
            Assert.Empty(await repository.GetByPurchaseAsync(999));
            Assert.Empty(await repository.GetByCustomerAsync(999));
            Assert.Empty(await repository.GetBySupplierAsync(999));
        }
    }
}
