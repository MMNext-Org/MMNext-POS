using System;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class SalesReportServiceTests
    {
        private readonly Mock<IReportMenusRepository> _reportMenuRepoMock = new();
        private readonly Mock<ISaleRepository> _saleRepoMock = new();
        private readonly Mock<ICustomerOutstandingRepository> _customerOutstandingRepoMock = new();
        private readonly Mock<ISupplierOutstandingRepository> _supplierOutstandingRepoMock = new();
        private readonly Mock<ISalesReturnRepository> _salesReturnRepoMock = new();
        private readonly Mock<ISalesReturnDetailRepository> _salesReturnDetailRepoMock = new();
        private readonly Mock<ISaleDetailRepository> _saleDetailRepoMock = new();
        private readonly Mock<IPaymentRepository> _paymentRepoMock = new();
        private readonly Mock<IAuditService> _auditServiceMock = new();
        private readonly Mock<IMenuRoleService> _menuRoleServiceMock = new();
        private readonly UserSession _userSession = new()
        {
            CurrentUser = new User { Id = 42, Username = "report-viewer" },
            Roles = new[] { new Role { Id = 42, Code = "CustomReportViewer" } }
        };

        private SalesReportService CreateService()
        {
            _reportMenuRepoMock
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new ReportMenus { Code = "SALE_HISTORY", IsReport = true } });
            _menuRoleServiceMock
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new MenuRole { RoleId = 42, MenuCode = "SALE_HISTORY", CanView = true } });
            _auditServiceMock
                .Setup(a => a.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);

            return new SalesReportService(
                _reportMenuRepoMock.Object,
                _saleRepoMock.Object,
                _customerOutstandingRepoMock.Object,
                _supplierOutstandingRepoMock.Object,
                _salesReturnRepoMock.Object,
                _salesReturnDetailRepoMock.Object,
                _saleDetailRepoMock.Object,
                _paymentRepoMock.Object,
                _auditServiceMock.Object,
                _userSession,
                _menuRoleServiceMock.Object);
        }

        [Fact]
        public async Task GenerateSalesInvoiceReportByNoAsync_ExistingInvoice_GeneratesReportForMatchingSale()
        {
            const string invoiceNo = "INV-2026-000042";
            var sale = new Sale
            {
                Id = 42,
                InvoiceNo = invoiceNo,
                SaleDate = new DateTime(2026, 11, 27, 14, 30, 0, DateTimeKind.Utc),
                CustomerId = 23,
                TotalAmount = 125.50m,
                Status = "Completed"
            };
            _saleRepoMock
                .Setup(repository => repository.GetByInvoiceNoAsync(invoiceNo, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);
            _saleRepoMock
                .Setup(repository => repository.GetByIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);
            _saleDetailRepoMock
                .Setup(repository => repository.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SaleDetail { ProductId = 4, Quantity = 2, UnitPrice = 50m, DiscountAmount = 5m, TaxAmount = 2.50m, LineTotal = 97.50m },
                    new SaleDetail { ProductId = 8, Quantity = 1, UnitPrice = 30m, DiscountAmount = 2m, TaxAmount = 0m, LineTotal = 28m }
                });
            _paymentRepoMock
                .Setup(repository => repository.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Payment { SaleId = sale.Id, Amount = 100m, Status = "Cleared" },
                    new Payment { SaleId = sale.Id, Amount = 25.50m, Status = "Completed" },
                    new Payment { SaleId = sale.Id, Amount = -10m, Status = "Reversed" },
                    new Payment { SaleId = sale.Id, Amount = 25.50m, Status = "Pending" }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateSalesInvoiceReportByNoAsync(invoiceNo);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal("Sales Invoice Report", reportData.GetProperty("ReportTitle").GetString());
            Assert.Equal(invoiceNo, reportData.GetProperty("InvoiceNo").GetString());
            Assert.Equal(sale.SaleDate, reportData.GetProperty("SaleDate").GetDateTime());
            Assert.Equal(sale.CustomerId, reportData.GetProperty("CustomerId").GetInt32());
            Assert.Equal(sale.TotalAmount, reportData.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(7m, reportData.GetProperty("DiscountAmount").GetDecimal());
            Assert.Equal(2.50m, reportData.GetProperty("TaxAmount").GetDecimal());
            Assert.Equal(sale.TotalAmount, reportData.GetProperty("NetAmount").GetDecimal());
            Assert.Equal(125.50m, reportData.GetProperty("AmountReceived").GetDecimal());
            Assert.Equal(10m, reportData.GetProperty("AmountReversed").GetDecimal());
            Assert.Equal(115.50m, reportData.GetProperty("PaidAmount").GetDecimal());
            Assert.Equal(sale.Status, reportData.GetProperty("Status").GetString());
            var lineItems = reportData.GetProperty("LineItems");
            Assert.Equal(2, lineItems.GetArrayLength());
            Assert.Equal(4, lineItems[0].GetProperty("ProductId").GetInt32());
            Assert.Equal(2, lineItems[0].GetProperty("Quantity").GetInt32());
            Assert.Equal(50m, lineItems[0].GetProperty("UnitPrice").GetDecimal());
            Assert.Equal(5m, lineItems[0].GetProperty("DiscountAmount").GetDecimal());
            Assert.Equal(2.50m, lineItems[0].GetProperty("TaxAmount").GetDecimal());
            Assert.Equal(97.50m, lineItems[0].GetProperty("LineTotal").GetDecimal());
            _saleRepoMock.Verify(
                repository => repository.GetByInvoiceNoAsync(invoiceNo, It.IsAny<CancellationToken>()),
                Times.Once);
            _saleRepoMock.Verify(
                repository => repository.GetByIdAsync(sale.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleIdAsync(sale.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            _paymentRepoMock.Verify(
                repository => repository.GetBySaleAsync(sale.Id, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesInvoiceReportByNoAsync_MissingInvoice_ThrowsKeyNotFoundException()
        {
            const string missingInvoiceNo = "INV-2026-999999";
            _saleRepoMock
                .Setup(repository => repository.GetByInvoiceNoAsync(missingInvoiceNo, It.IsAny<CancellationToken>()))
                .ReturnsAsync((Sale?)null);

            var service = CreateService();

            var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
                () => service.GenerateSalesInvoiceReportByNoAsync(missingInvoiceNo));

            Assert.Equal($"Sales invoice {missingInvoiceNo} not found", exception.Message);
            _saleRepoMock.Verify(
                repository => repository.GetByInvoiceNoAsync(missingInvoiceNo, It.IsAny<CancellationToken>()),
                Times.Once);
            _saleRepoMock.Verify(
                repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _paymentRepoMock.Verify(
                repository => repository.GetBySaleAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesHistoryReportAsync_DirectApplicationCallWithoutMenuGrant_IsRejectedBeforeReadingSales()
        {
            var service = CreateService();
            _menuRoleServiceMock
                .Setup(menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<MenuRole>());

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                service.GenerateSalesHistoryReportAsync(
                    customerId: null,
                    fromDate: new DateTime(2026, 11, 29),
                    toDate: new DateTime(2026, 11, 29),
                    status: null,
                    locationId: null));

            Assert.Equal("The current user is not allowed to view report 'SALE_HISTORY'.", exception.Message);
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Theory]
        [InlineData("unauthenticated", 0, 0)]
        [InlineData("inactive-role", 0, 0)]
        [InlineData("missing-report-menu", 1, 0)]
        [InlineData("deleted-grant", 1, 1)]
        [InlineData("can-view-false", 1, 1)]
        public async Task GenerateSalesByDateRangeAsync_RequiresSalesHistoryGrantBeforeReadingSales(
            string denialCase,
            int expectedReportMenuReads,
            int expectedPermissionReads)
        {
            var service = CreateService();
            switch (denialCase)
            {
                case "unauthenticated":
                    _userSession.Clear();
                    break;
                case "inactive-role":
                    _userSession.Roles = new[]
                    {
                        new Role { Id = 42, Code = "InactiveReportViewer", IsActive = false }
                    };
                    break;
                case "missing-report-menu":
                    _reportMenuRepoMock
                        .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                        .ReturnsAsync(Array.Empty<ReportMenus>());
                    break;
                case "deleted-grant":
                    _menuRoleServiceMock
                        .Setup(menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new[]
                        {
                            new MenuRole
                            {
                                RoleId = 42,
                                MenuCode = "SALE_HISTORY",
                                CanView = true,
                                IsDeleted = true
                            }
                        });
                    break;
                case "can-view-false":
                    _menuRoleServiceMock
                        .Setup(menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()))
                        .ReturnsAsync(new[]
                        {
                            new MenuRole { RoleId = 42, MenuCode = "SALE_HISTORY", CanView = false }
                        });
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(denialCase), denialCase, "Unknown denial case.");
            }

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                service.GenerateSalesByDateRangeAsync(
                    new DateTime(2026, 11, 29),
                    new DateTime(2026, 11, 29)));

            Assert.Equal("The current user is not allowed to view report 'SALE_HISTORY'.", exception.Message);
            _reportMenuRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Exactly(expectedReportMenuReads));
            _menuRoleServiceMock.Verify(
                menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Exactly(expectedPermissionReads));
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesHistoryReportAsync_OnlyPostedSalesContributeToRevenue_WhileVoidedRowsRemainVisible()
        {
            var saleDate = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var sales = new[]
            {
                new Sale { Id = 1, InvoiceNo = "INV-1", SaleDate = saleDate, TotalAmount = 100m, Status = "Completed" },
                new Sale { Id = 2, InvoiceNo = "INV-2", SaleDate = saleDate, TotalAmount = 40m, Status = "PartiallyReturned" },
                new Sale { Id = 3, InvoiceNo = "INV-3", SaleDate = saleDate, TotalAmount = 30m, Status = "Returned" },
                new Sale { Id = 4, InvoiceNo = "INV-4", SaleDate = saleDate, TotalAmount = 20m, Status = "Voided" },
                new Sale { Id = 5, InvoiceNo = "INV-5", SaleDate = saleDate, TotalAmount = 50m, Status = "Pending" }
            };
            _saleRepoMock
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(sales);
            var service = CreateService();

            var reportBytes = await service.GenerateSalesHistoryReportAsync(
                customerId: null,
                fromDate: saleDate.Date,
                toDate: saleDate.Date.AddDays(1));

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(5, reportData.GetProperty("TotalSales").GetInt32());
            Assert.Equal("Count of listed rows (maximum 50), including all statuses.", reportData.GetProperty("TotalSalesMeaning").GetString());
            Assert.Equal(3, reportData.GetProperty("PostedSalesCount").GetInt32());
            Assert.Equal(170m, reportData.GetProperty("TotalRevenue").GetDecimal());
            Assert.Contains("gross sale amounts", reportData.GetProperty("RevenueBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("returns not deducted", reportData.GetProperty("RevenueBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("capped at 50", reportData.GetProperty("RevenueScope").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("regardless of status", reportData.GetProperty("SalesRowAmountBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            var historyRows = reportData.GetProperty("Sales");
            Assert.Equal(5, historyRows.GetArrayLength());
            Assert.Equal(
                new[] { "Completed", "PartiallyReturned", "Returned", "Voided", "Pending" },
                historyRows.EnumerateArray().Select(row => row.GetProperty("Status").GetString()));
            Assert.Contains(historyRows.EnumerateArray(), row => row.GetProperty("Status").GetString() == "Voided");
            Assert.Contains(historyRows.EnumerateArray(), row => row.GetProperty("Status").GetString() == "Pending");
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task SalesHistoryInterface_OverloadFiltersByStatusAndLocation()
        {
            var saleDate = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            _saleRepoMock
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Sale { Id = 1, InvoiceNo = "INV-MATCH", SaleDate = saleDate, TotalAmount = 40m, Status = "Completed", LocationId = 7 },
                    new Sale { Id = 2, InvoiceNo = "INV-OTHER-LOCATION", SaleDate = saleDate, TotalAmount = 60m, Status = "Completed", LocationId = 8 },
                    new Sale { Id = 3, InvoiceNo = "INV-OTHER-STATUS", SaleDate = saleDate, TotalAmount = 80m, Status = "Pending", LocationId = 7 }
                });
            ISalesReportService service = CreateService();

            var reportBytes = await service.GenerateSalesHistoryReportAsync(
                customerId: null,
                fromDate: saleDate.Date,
                toDate: saleDate.Date,
                status: "completed",
                locationId: 7);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(1, reportData.GetProperty("TotalSales").GetInt32());
            Assert.Equal(1, reportData.GetProperty("PostedSalesCount").GetInt32());
            Assert.Equal(40m, reportData.GetProperty("TotalRevenue").GetDecimal());
            var sale = Assert.Single(reportData.GetProperty("Sales").EnumerateArray());
            Assert.Equal("INV-MATCH", sale.GetProperty("InvoiceNo").GetString());
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesDateReportsAsync_UsesInclusiveUtcCalendarDaysAtBothBoundaries()
        {
            // Date picker values are calendar dates, not instants to convert from local time.
            var fromDate = new DateTime(2026, 11, 1, 18, 30, 0, DateTimeKind.Local);
            var toDate = new DateTime(2026, 11, 30, 7, 45, 0, DateTimeKind.Local);
            var fromDateUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDateUtc = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var toDateExclusiveUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            var sales = new[]
            {
                new Sale { Id = 1, InvoiceNo = "INV-BEFORE", SaleDate = fromDateUtc.AddTicks(-1), TotalAmount = 11m, Status = "Completed" },
                new Sale { Id = 2, InvoiceNo = "INV-START", SaleDate = fromDateUtc, TotalAmount = 10m, Status = "Completed" },
                new Sale { Id = 3, InvoiceNo = "INV-END", SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 20m, Status = "Returned" },
                new Sale { Id = 4, InvoiceNo = "INV-AFTER", SaleDate = toDateExclusiveUtc, TotalAmount = 13m, Status = "Completed" }
            };
            _saleRepoMock
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(sales);
            var service = CreateService();

            var historyBytes = await service.GenerateSalesHistoryReportAsync(null, fromDate, toDate);
            var dateRangeBytes = await service.GenerateSalesByDateRangeAsync(fromDate, toDate);

            using var historyReport = JsonDocument.Parse(Encoding.UTF8.GetString(historyBytes));
            using var dateRangeReport = JsonDocument.Parse(Encoding.UTF8.GetString(dateRangeBytes));
            foreach (var reportData in new[] { historyReport.RootElement, dateRangeReport.RootElement })
            {
                Assert.Equal(fromDateUtc, reportData.GetProperty("FromDate").GetDateTime());
                Assert.Equal(toDateUtc, reportData.GetProperty("ToDate").GetDateTime());
                Assert.Equal("SaleDate", reportData.GetProperty("SalesDateFilter").GetString());
                Assert.Equal("UTC", reportData.GetProperty("DateRangeTimeZone").GetString());
                Assert.True(reportData.GetProperty("DateRangeEndInclusive").GetBoolean());
                Assert.Equal(2, reportData.GetProperty("TotalSales").GetInt32());
                Assert.Equal(2, reportData.GetProperty("PostedSalesCount").GetInt32());
                Assert.Equal(30m, reportData.GetProperty("TotalRevenue").GetDecimal());
                var rows = reportData.GetProperty("Sales");
                Assert.Equal(2, rows.GetArrayLength());
                Assert.Equal(
                    new[] { "INV-END", "INV-START" },
                    rows.EnumerateArray().Select(row => row.GetProperty("InvoiceNo").GetString()));
            }
        }

        [Fact]
        public async Task GenerateSalesByDateRangeAsync_OnlyPostedSalesContributeToGrossRevenue_WhileAllRowsRemainVisible()
        {
            var saleDate = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            var sales = new[]
            {
                new Sale { Id = 1, InvoiceNo = "INV-1", SaleDate = saleDate, TotalAmount = 100m, Status = "Completed" },
                new Sale { Id = 2, InvoiceNo = "INV-2", SaleDate = saleDate, TotalAmount = 40m, Status = "PartiallyReturned" },
                new Sale { Id = 3, InvoiceNo = "INV-3", SaleDate = saleDate, TotalAmount = 30m, Status = "Returned" },
                new Sale { Id = 4, InvoiceNo = "INV-4", SaleDate = saleDate, TotalAmount = 20m, Status = "Voided" },
                new Sale { Id = 5, InvoiceNo = "INV-5", SaleDate = saleDate, TotalAmount = 50m, Status = "Pending" }
            };
            _saleRepoMock
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(sales);
            var service = CreateService();

            var reportBytes = await service.GenerateSalesByDateRangeAsync(saleDate.Date, saleDate.Date.AddDays(1));

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(5, reportData.GetProperty("TotalSales").GetInt32());
            Assert.Contains("including non-posted statuses", reportData.GetProperty("TotalSalesMeaning").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(3, reportData.GetProperty("PostedSalesCount").GetInt32());
            Assert.Equal(170m, reportData.GetProperty("TotalRevenue").GetDecimal());
            Assert.Contains("gross sale amounts", reportData.GetProperty("RevenueBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("including fully returned sales", reportData.GetProperty("RevenueBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("returns not deducted", reportData.GetProperty("RevenueBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Contains("regardless of status", reportData.GetProperty("SalesRowAmountBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            var rows = reportData.GetProperty("Sales");
            Assert.Equal(5, rows.GetArrayLength());
            Assert.Equal(
                new[] { "Completed", "PartiallyReturned", "Returned", "Voided", "Pending" },
                rows.EnumerateArray().Select(row => row.GetProperty("Status").GetString()));
            Assert.Equal(new[] { 100m, 40m, 30m, 20m, 50m },
                rows.EnumerateArray().Select(row => row.GetProperty("TotalAmount").GetDecimal()));
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesSummaryBySupplierAsync_ThrowsWhenSupplierAttributionIsUnavailable()
        {
            var service = CreateService();

            var exception = await Assert.ThrowsAsync<NotSupportedException>(() =>
                service.GenerateSalesSummaryBySupplierAsync(
                    supplierId: null,
                    fromDate: new DateTime(2026, 11, 1),
                    toDate: new DateTime(2026, 11, 30)));

            Assert.Equal(
                "Sales summary by supplier cannot be generated: products and sales lines have no reliable supplier attribution. Purchase history records suppliers per purchase, but does not identify which supplier supplied the stock that was sold.",
                exception.Message);
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesSummaryByProductAsync_UsesRequestedDateRangeAndAggregatesPersistedSaleLines()
        {
            var fromDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDate = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);
            var saleDetails = new[]
            {
                new SaleDetail
                {
                    Id = 1,
                    SaleId = 20,
                    ProductId = 4,
                    Quantity = 2,
                    UnitPrice = 5m,
                    DiscountAmount = 1m,
                    TaxAmount = 0.50m,
                    LineTotal = 9.50m,
                    Product = new Product { Id = 4, Sku = "BLK-01", Name = "Toy Blocks" }
                },
                new SaleDetail
                {
                    Id = 2,
                    SaleId = 21,
                    ProductId = 4,
                    Quantity = 1,
                    UnitPrice = 5m,
                    TaxAmount = 0.25m,
                    LineTotal = 5.25m,
                    Product = new Product { Id = 4, Sku = "BLK-01", Name = "Toy Blocks" }
                },
                new SaleDetail
                {
                    Id = 3,
                    SaleId = 22,
                    ProductId = 8,
                    Quantity = 1,
                    UnitPrice = 10m,
                    DiscountAmount = 2m,
                    TaxAmount = 0.50m,
                    LineTotal = 8.50m,
                    Product = new Product { Id = 8, Sku = "PZL-01", Name = "Puzzle" }
                }
            };
            _saleDetailRepoMock
                .Setup(repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(saleDetails);
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SalesReturn>());
            _salesReturnDetailRepoMock
                .Setup(repository => repository.GetByReturnDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SalesReturnDetail>());

            var service = CreateService();

            var reportBytes = await service.GenerateSalesSummaryByProductAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(fromDate, reportData.GetProperty("FromDate").GetDateTime());
            Assert.Equal(toDate, reportData.GetProperty("ToDate").GetDateTime());
            Assert.Equal(2, reportData.GetProperty("TotalProducts").GetInt32());
            Assert.Equal(4, reportData.GetProperty("TotalQuantitySold").GetInt64());
            Assert.Equal(25m, reportData.GetProperty("TotalGrossSales").GetDecimal());
            Assert.Equal(3m, reportData.GetProperty("TotalDiscountAmount").GetDecimal());
            Assert.Equal(1.25m, reportData.GetProperty("TotalTaxAmount").GetDecimal());
            Assert.Equal(23.25m, reportData.GetProperty("TotalSalesLineTotal").GetDecimal());
            Assert.Equal(23.25m, reportData.GetProperty("TotalSalesAmount").GetDecimal());

            var items = reportData.GetProperty("Items");
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(4, items[0].GetProperty("ProductId").GetInt32());
            Assert.Equal("Toy Blocks", items[0].GetProperty("ProductName").GetString());
            Assert.Equal("BLK-01", items[0].GetProperty("Sku").GetString());
            Assert.Equal(3, items[0].GetProperty("QuantitySold").GetInt64());
            Assert.Equal(15m, items[0].GetProperty("GrossSales").GetDecimal());
            Assert.Equal(1m, items[0].GetProperty("DiscountAmount").GetDecimal());
            Assert.Equal(0.75m, items[0].GetProperty("TaxAmount").GetDecimal());
            Assert.Equal(14.75m, items[0].GetProperty("SalesLineTotal").GetDecimal());
            Assert.Equal(14.75m, items[0].GetProperty("SalesAmount").GetDecimal());
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesSummaryByProductAsync_NoSaleLines_ReturnsZeroTotalsAndNoItems()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _saleDetailRepoMock
                .Setup(repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SaleDetail>());

            var service = CreateService();

            var reportBytes = await service.GenerateSalesSummaryByProductAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(0, reportData.GetProperty("TotalProducts").GetInt32());
            Assert.Equal(0, reportData.GetProperty("TotalQuantitySold").GetInt64());
            Assert.Equal(0m, reportData.GetProperty("TotalGrossSales").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalDiscountAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalTaxAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalSalesLineTotal").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalSalesAmount").GetDecimal());
            Assert.Equal(0, reportData.GetProperty("TotalQuantityReturned").GetInt64());
            Assert.Equal(0m, reportData.GetProperty("TotalReturnAmount").GetDecimal());
            Assert.Equal("SaleDate", reportData.GetProperty("SalesDateFilter").GetString());
            Assert.Equal("ReturnDate", reportData.GetProperty("ReturnDateFilter").GetString());
            Assert.True(reportData.GetProperty("DateRangeEndInclusive").GetBoolean());
            Assert.Empty(reportData.GetProperty("Items").EnumerateArray());
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
            _salesReturnDetailRepoMock.Verify(
                repository => repository.GetByReturnDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesSummaryByProductAsync_UsesSeparateSaleAndReturnDatesAndDoesNotEstimateMultiProductReturnAmounts()
        {
            var fromDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDate = new DateTime(2026, 11, 30, 23, 59, 59, DateTimeKind.Utc);
            _saleDetailRepoMock
                .Setup(repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SaleDetail
                    {
                        Id = 100,
                        SaleId = 30,
                        ProductId = 4,
                        Quantity = 2,
                        UnitPrice = 10m,
                        LineTotal = 19m,
                        Product = new Product { Id = 4, Sku = "BLK-01", Name = "Toy Blocks" }
                    }
                });
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SalesReturn { Id = 501, ReturnNo = "RET-501", SaleId = 30, ReturnDate = fromDate, TotalAmount = 5.50m, Status = "Completed" },
                    new SalesReturn { Id = 502, ReturnNo = "RET-502", SaleId = 31, ReturnDate = toDate, TotalAmount = 12.50m, Status = "Completed" },
                    new SalesReturn { Id = 503, ReturnNo = "RET-503", SaleId = 32, ReturnDate = toDate, TotalAmount = 99m, Status = "Cancelled" }
                });
            _salesReturnDetailRepoMock
                .Setup(repository => repository.GetByReturnDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SalesReturnDetail
                    {
                        Id = 1,
                        SalesReturnId = 501,
                        SaleDetailId = 100,
                        ProductId = 4,
                        Quantity = 1,
                        UnitPrice = 10m,
                        LineTotal = 10m,
                        Product = new Product { Id = 4, Sku = "BLK-01", Name = "Toy Blocks" }
                    },
                    new SalesReturnDetail
                    {
                        Id = 2,
                        SalesReturnId = 502,
                        SaleDetailId = 101,
                        ProductId = 8,
                        Quantity = 1,
                        UnitPrice = 10m,
                        LineTotal = 100m,
                        Product = new Product { Id = 8, Sku = "PZL-01", Name = "Puzzle" }
                    },
                    new SalesReturnDetail
                    {
                        Id = 3,
                        SalesReturnId = 502,
                        SaleDetailId = 102,
                        ProductId = 9,
                        Quantity = 2,
                        UnitPrice = 10m,
                        LineTotal = 200m,
                        Product = new Product { Id = 9, Sku = "BOOK-01", Name = "Learning Book" }
                    },
                    new SalesReturnDetail
                    {
                        Id = 4,
                        SalesReturnId = 503,
                        SaleDetailId = 103,
                        ProductId = 4,
                        Quantity = 5,
                        UnitPrice = 10m,
                        LineTotal = 50m,
                        Product = new Product { Id = 4, Sku = "BLK-01", Name = "Toy Blocks" }
                    }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateSalesSummaryByProductAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal("SaleDate", reportData.GetProperty("SalesDateFilter").GetString());
            Assert.Equal("ReturnDate", reportData.GetProperty("ReturnDateFilter").GetString());
            Assert.True(reportData.GetProperty("DateRangeEndInclusive").GetBoolean());
            Assert.Equal(2, reportData.GetProperty("TotalQuantitySold").GetInt64());
            Assert.Equal(19m, reportData.GetProperty("TotalSalesAmount").GetDecimal());
            Assert.Equal(4, reportData.GetProperty("TotalQuantityReturned").GetInt64());
            Assert.Equal(18m, reportData.GetProperty("TotalReturnAmount").GetDecimal());
            Assert.Equal(12.50m, reportData.GetProperty("UnallocatedReturnAmount").GetDecimal());
            Assert.False(reportData.GetProperty("ReturnAmountAllocationComplete").GetBoolean());
            Assert.False(string.IsNullOrWhiteSpace(reportData.GetProperty("ReturnAmountNote").GetString()));

            var items = reportData.GetProperty("Items");
            Assert.Equal(3, items.GetArrayLength());
            var soldAndReturned = Assert.Single(items.EnumerateArray(), item => item.GetProperty("ProductId").GetInt32() == 4);
            Assert.Equal(19m, soldAndReturned.GetProperty("SalesAmount").GetDecimal());
            Assert.Equal(1, soldAndReturned.GetProperty("QuantityReturned").GetInt64());
            Assert.Equal(5.50m, soldAndReturned.GetProperty("ReturnAmount").GetDecimal());
            Assert.Equal("Known", soldAndReturned.GetProperty("ReturnAmountStatus").GetString());

            var returnedOnlyProduct = Assert.Single(items.EnumerateArray(), item => item.GetProperty("ProductId").GetInt32() == 8);
            Assert.Equal(1, returnedOnlyProduct.GetProperty("QuantityReturned").GetInt64());
            Assert.Equal("Puzzle", returnedOnlyProduct.GetProperty("ProductName").GetString());
            Assert.Equal(JsonValueKind.Null, returnedOnlyProduct.GetProperty("ReturnAmount").ValueKind);
            Assert.Equal("Unavailable", returnedOnlyProduct.GetProperty("ReturnAmountStatus").GetString());

            var returnedOnlyBook = Assert.Single(items.EnumerateArray(), item => item.GetProperty("ProductId").GetInt32() == 9);
            Assert.Equal(2, returnedOnlyBook.GetProperty("QuantityReturned").GetInt64());
            Assert.Equal(JsonValueKind.Null, returnedOnlyBook.GetProperty("ReturnAmount").ValueKind);
            Assert.Equal("Unavailable", returnedOnlyBook.GetProperty("ReturnAmountStatus").GetString());

            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
            _salesReturnRepoMock.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
            _salesReturnDetailRepoMock.Verify(
                repository => repository.GetByReturnDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesReturnReportAsync_ExistingReturn_UsesSalesReturnData()
        {
            var salesReturn = new SalesReturn
            {
                Id = 42,
                ReturnNo = "SRET-2026-000042",
                SaleId = 17,
                CustomerId = 23,
                ReturnDate = new DateTime(2026, 11, 27, 14, 30, 0, DateTimeKind.Utc),
                TotalAmount = 125.50m,
                Status = "Completed"
            };
            _salesReturnRepoMock
                .Setup(repository => repository.GetByIdAsync(salesReturn.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(salesReturn);

            var service = CreateService();

            var reportBytes = await service.GenerateSalesReturnReportAsync(salesReturn.Id);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal("Sales Return Report", reportData.GetProperty("ReportTitle").GetString());
            Assert.Equal(salesReturn.ReturnNo, reportData.GetProperty("ReturnNo").GetString());
            Assert.Equal(salesReturn.ReturnDate, reportData.GetProperty("ReturnDate").GetDateTime());
            Assert.Equal(salesReturn.SaleId, reportData.GetProperty("SaleId").GetInt32());
            Assert.Equal(salesReturn.CustomerId, reportData.GetProperty("CustomerId").GetInt32());
            Assert.Equal(salesReturn.TotalAmount, reportData.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(salesReturn.Status, reportData.GetProperty("Status").GetString());
            Assert.False(reportData.TryGetProperty("SupplierId", out _));
            _salesReturnRepoMock.Verify(
                repository => repository.GetByIdAsync(salesReturn.Id, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesReturnReportAsync_MissingReturn_ThrowsKeyNotFoundException()
        {
            const int missingReturnId = 404;
            _salesReturnRepoMock
                .Setup(repository => repository.GetByIdAsync(missingReturnId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((SalesReturn?)null);

            var service = CreateService();

            var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
                () => service.GenerateSalesReturnReportAsync(missingReturnId));

            Assert.Equal($"Sales return {missingReturnId} not found", exception.Message);
            _salesReturnRepoMock.Verify(
                repository => repository.GetByIdAsync(missingReturnId, It.IsAny<CancellationToken>()),
                Times.Once);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesReturnSummaryAsync_UsesRequestedDateRangeIncludingBothBoundaries()
        {
            var fromDate = new DateTime(2026, 11, 1, 8, 30, 0, DateTimeKind.Utc);
            var toDate = new DateTime(2026, 11, 30, 17, 45, 0, DateTimeKind.Utc);
            var boundaryReturns = new[]
            {
                new SalesReturn
                {
                    Id = 101,
                    ReturnNo = "SRET-2026-000101",
                    SaleId = 41,
                    CustomerId = 7,
                    ReturnDate = fromDate,
                    TotalAmount = 12.50m,
                    Status = "Completed"
                },
                new SalesReturn
                {
                    Id = 102,
                    ReturnNo = "SRET-2026-000102",
                    SaleId = 42,
                    CustomerId = 8,
                    ReturnDate = toDate,
                    TotalAmount = 17.50m,
                    Status = "Completed"
                }
            };
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(boundaryReturns);

            var service = CreateService();

            var reportBytes = await service.GenerateSalesReturnSummaryAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(fromDate, reportData.GetProperty("FromDate").GetDateTime());
            Assert.Equal(toDate, reportData.GetProperty("ToDate").GetDateTime());
            Assert.Equal(2, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(30m, reportData.GetProperty("TotalRefunded").GetDecimal());
            Assert.Equal(2, reportData.GetProperty("Items").GetArrayLength());
            Assert.Equal(fromDate, reportData.GetProperty("Items")[0].GetProperty("ReturnDate").GetDateTime());
            Assert.Equal(toDate, reportData.GetProperty("Items")[1].GetProperty("ReturnDate").GetDateTime());
            _salesReturnRepoMock.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesReturnSummaryAsync_OnlyCompletedNonDeletedReturnsContributeToTotalsAndItems()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SalesReturn { Id = 301, ReturnNo = "RET-COMPLETED", ReturnDate = fromDate, TotalAmount = 10m, Status = "Completed" },
                    new SalesReturn { Id = 302, ReturnNo = "RET-COMPLETED-LOWERCASE", ReturnDate = fromDate, TotalAmount = 2m, Status = "completed" },
                    new SalesReturn { Id = 303, ReturnNo = "RET-VOIDED", ReturnDate = fromDate, TotalAmount = 100m, Status = "Voided" },
                    new SalesReturn { Id = 304, ReturnNo = "RET-PENDING", ReturnDate = fromDate, TotalAmount = 50m, Status = "Pending" },
                    new SalesReturn { Id = 305, ReturnNo = "RET-DELETED", ReturnDate = fromDate, TotalAmount = 500m, Status = "Completed", IsDeleted = true }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateSalesReturnSummaryAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(2, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(12m, reportData.GetProperty("TotalRefunded").GetDecimal());
            var items = reportData.GetProperty("Items");
            Assert.Equal(2, items.GetArrayLength());
            Assert.Equal(
                new[] { "RET-COMPLETED", "RET-COMPLETED-LOWERCASE" },
                items.EnumerateArray().Select(item => item.GetProperty("ReturnNo").GetString()));
            Assert.All(
                items.EnumerateArray(),
                item => Assert.Equal("Completed", item.GetProperty("Status").GetString(), ignoreCase: true));
        }

        [Theory]
        [InlineData("product-summary")]
        [InlineData("sales-return-summary")]
        public async Task GenerateSalesSummaryReports_RequireSalesHistoryViewGrantBeforeAuditOrDataReads(string reportKind)
        {
            var service = CreateService();
            _menuRoleServiceMock
                .Setup(menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<MenuRole>());

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
            {
                if (reportKind == "product-summary")
                {
                    await service.GenerateSalesSummaryByProductAsync(
                        new DateTime(2026, 11, 1),
                        new DateTime(2026, 11, 30));
                }
                else if (reportKind == "sales-return-summary")
                {
                    await service.GenerateSalesReturnSummaryAsync(
                        new DateTime(2026, 11, 1),
                        new DateTime(2026, 11, 30));
                }
                else
                {
                    throw new ArgumentOutOfRangeException(nameof(reportKind), reportKind, "Unknown summary report kind.");
                }
            });

            Assert.Equal("The current user is not allowed to view report 'SALE_HISTORY'.", exception.Message);
            _reportMenuRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _menuRoleServiceMock.Verify(
                menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _saleDetailRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _salesReturnRepoMock.Verify(
                repository => repository.GetByDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _salesReturnDetailRepoMock.Verify(
                repository => repository.GetByReturnDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesReturnSummaryAsync_NoReturns_ReturnsZeroTotalsAndNoItems()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SalesReturn>());

            var service = CreateService();

            var reportBytes = await service.GenerateSalesReturnSummaryAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(0, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(0m, reportData.GetProperty("TotalRefunded").GetDecimal());
            Assert.Empty(reportData.GetProperty("Items").EnumerateArray());
            _salesReturnRepoMock.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesReturnSummaryAsync_MultipleReturns_AggregatesActualAmountsAndDetails()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var salesReturns = new List<SalesReturn>
            {
                new()
                {
                    Id = 201,
                    ReturnNo = "SRET-2026-000201",
                    SaleId = 61,
                    CustomerId = 10,
                    ReturnDate = new DateTime(2026, 11, 3),
                    TotalAmount = 10.25m,
                    Status = "Completed"
                },
                new()
                {
                    Id = 202,
                    ReturnNo = "SRET-2026-000202",
                    SaleId = 62,
                    CustomerId = 11,
                    ReturnDate = new DateTime(2026, 11, 12),
                    TotalAmount = 4.50m,
                    Status = "Completed"
                },
                new()
                {
                    Id = 203,
                    ReturnNo = "SRET-2026-000203",
                    SaleId = 63,
                    CustomerId = null,
                    ReturnDate = new DateTime(2026, 11, 28),
                    TotalAmount = 8.25m,
                    Status = "Completed"
                }
            };
            _salesReturnRepoMock
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(salesReturns);

            var service = CreateService();

            var reportBytes = await service.GenerateSalesReturnSummaryAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(3, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(23m, reportData.GetProperty("TotalRefunded").GetDecimal());
            var items = reportData.GetProperty("Items");
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal("SRET-2026-000201", items[0].GetProperty("ReturnNo").GetString());
            Assert.Equal(10.25m, items[0].GetProperty("TotalAmount").GetDecimal());
            Assert.Equal("SRET-2026-000202", items[1].GetProperty("ReturnNo").GetString());
            Assert.Equal("SRET-2026-000203", items[2].GetProperty("ReturnNo").GetString());
            Assert.Equal(JsonValueKind.Null, items[2].GetProperty("CustomerId").ValueKind);
            _salesReturnRepoMock.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesSummaryByCustomerAsync_WithoutSalesHistoryViewGrant_IsRejectedBeforeAuditOrDataReads()
        {
            var service = CreateService();
            _menuRoleServiceMock
                .Setup(menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<MenuRole>());

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
                service.GenerateSalesSummaryByCustomerAsync(
                    new DateTime(2026, 11, 29),
                    new DateTime(2026, 11, 29)));

            Assert.Equal("The current user is not allowed to view report 'SALE_HISTORY'.", exception.Message);
            _reportMenuRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _menuRoleServiceMock.Verify(
                menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _saleRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(
                    It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _salesReturnRepoMock.Verify(
                repository => repository.GetCompletedBySaleDateRangeAsync(
                    It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateSalesSummaryByCustomerAsync_UsesUtcInclusiveDatesAndGroupsByCustomerIdIncludingWalkIns()
        {
            var fromDate = new DateTime(2026, 11, 1, 13, 45, 0, DateTimeKind.Unspecified);
            var toDate = new DateTime(2026, 11, 30, 18, 20, 0, DateTimeKind.Unspecified);
            var fromDateUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDateExclusiveUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            _saleRepoMock
                .Setup(repository => repository.GetBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Sale { Id = 1, CustomerId = 12, CustomerName = "Toy Shop", SaleDate = fromDateUtc, TotalAmount = 75m, Status = "Completed" },
                    new Sale { Id = 2, CustomerId = 12, CustomerName = "Toy Shop", SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 25m, Status = "PartiallyReturned" },
                    new Sale { Id = 3, CustomerId = 18, CustomerName = "Toy Shop", SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 60m, Status = "Returned" },
                    new Sale { Id = 4, CustomerId = null, CustomerName = null, SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 15m, Status = "Completed" },
                    new Sale { Id = 5, CustomerId = 12, CustomerName = "Toy Shop", SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 900m, Status = "Voided" },
                    new Sale { Id = 6, CustomerId = null, CustomerName = null, SaleDate = toDateExclusiveUtc.AddTicks(-1), TotalAmount = 800m, Status = "Pending" }
                });
            _salesReturnRepoMock
                .Setup(repository => repository.GetCompletedBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SalesReturn { Id = 101, SaleId = 2, ReturnDate = new DateTime(2026, 12, 3), TotalAmount = 5m, Status = "Completed" },
                    new SalesReturn { Id = 102, SaleId = 3, ReturnDate = new DateTime(2026, 12, 4), TotalAmount = 60m, Status = "Completed" },
                    new SalesReturn { Id = 103, SaleId = 5, ReturnDate = new DateTime(2026, 11, 10), TotalAmount = 25m, Status = "Completed" },
                    new SalesReturn { Id = 104, SaleId = 2, ReturnDate = new DateTime(2026, 11, 11), TotalAmount = 100m, Status = "Pending" },
                    new SalesReturn { Id = 105, SaleId = 2, ReturnDate = new DateTime(2026, 11, 12), TotalAmount = 100m, Status = "Completed", IsDeleted = true }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateSalesSummaryByCustomerAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal("Sales Summary by Customer Report", reportData.GetProperty("ReportTitle").GetString());
            Assert.Equal(fromDateUtc, reportData.GetProperty("FromDate").GetDateTime());
            Assert.Equal(new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), reportData.GetProperty("ToDate").GetDateTime());
            Assert.Equal("SaleDate", reportData.GetProperty("SalesDateFilter").GetString());
            Assert.Equal("UTC", reportData.GetProperty("DateRangeTimeZone").GetString());
            Assert.True(reportData.GetProperty("DateRangeEndInclusive").GetBoolean());
            Assert.Equal(2, reportData.GetProperty("TotalCustomers").GetInt32());
            Assert.Equal(4, reportData.GetProperty("TotalSales").GetInt32());
            Assert.Contains("only posted sales", reportData.GetProperty("SalesCountBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(175m, reportData.GetProperty("TotalGrossSalesAmount").GetDecimal());
            Assert.Contains("returns not deducted", reportData.GetProperty("SalesAmountBasis").GetString(), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(65m, reportData.GetProperty("TotalReturnAmount").GetDecimal());
            Assert.Equal(110m, reportData.GetProperty("TotalNetSalesAmount").GetDecimal());
            Assert.Contains("regardless of ReturnDate", reportData.GetProperty("ReturnAmountBasis").GetString(), StringComparison.Ordinal);
            Assert.Contains("not proof of an external cash refund", reportData.GetProperty("ReturnAmountBasis").GetString(), StringComparison.Ordinal);
            Assert.Contains("not a historical snapshot", reportData.GetProperty("NetSalesAmountBasis").GetString(), StringComparison.Ordinal);
            Assert.Contains("not filtered by ReturnDate", reportData.GetProperty("ReturnDateFilter").GetString(), StringComparison.Ordinal);
            Assert.Contains("not captured as sale-time snapshots", reportData.GetProperty("CustomerNameBasis").GetString(), StringComparison.OrdinalIgnoreCase);

            var items = reportData.GetProperty("Items");
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal(12, items[0].GetProperty("CustomerId").GetInt32());
            Assert.Equal("Toy Shop", items[0].GetProperty("CustomerName").GetString());
            Assert.Equal(2, items[0].GetProperty("NumberOfSales").GetInt32());
            Assert.Equal(100m, items[0].GetProperty("GrossSalesAmount").GetDecimal());
            Assert.Equal(5m, items[0].GetProperty("ReturnAmount").GetDecimal());
            Assert.Equal(95m, items[0].GetProperty("NetSalesAmount").GetDecimal());
            Assert.Equal(18, items[1].GetProperty("CustomerId").GetInt32());
            Assert.Equal("Toy Shop", items[1].GetProperty("CustomerName").GetString());
            Assert.Equal(60m, items[1].GetProperty("GrossSalesAmount").GetDecimal());
            Assert.Equal(60m, items[1].GetProperty("ReturnAmount").GetDecimal());
            Assert.Equal(0m, items[1].GetProperty("NetSalesAmount").GetDecimal());
            Assert.Equal(JsonValueKind.Null, items[2].GetProperty("CustomerId").ValueKind);
            Assert.Equal("Unassigned / walk-in (no customer captured)", items[2].GetProperty("CustomerName").GetString());
            Assert.True(items[2].GetProperty("IsUnassigned").GetBoolean());
            Assert.Equal(15m, items[2].GetProperty("GrossSalesAmount").GetDecimal());
            Assert.Equal(0m, items[2].GetProperty("ReturnAmount").GetDecimal());
            Assert.Equal(15m, items[2].GetProperty("NetSalesAmount").GetDecimal());
            _saleRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()),
                Times.Once);
            _salesReturnRepoMock.Verify(
                repository => repository.GetCompletedBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()),
                Times.Once);
            _reportMenuRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _menuRoleServiceMock.Verify(
                menuRoleService => menuRoleService.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    nameof(SalesReportService),
                    0,
                    "GenerateSalesSummaryByCustomerReport",
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSalesSummaryByCustomerAsync_NoSalesInRange_ReturnsTrueZeroSummary()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var fromDateUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc);
            var toDateExclusiveUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
            _saleRepoMock
                .Setup(repository => repository.GetBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Sale>());

            var service = CreateService();

            var reportBytes = await service.GenerateSalesSummaryByCustomerAsync(fromDate, toDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(0, reportData.GetProperty("TotalCustomers").GetInt32());
            Assert.Equal(0, reportData.GetProperty("TotalSales").GetInt32());
            Assert.Equal(0m, reportData.GetProperty("TotalGrossSalesAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalReturnAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("TotalNetSalesAmount").GetDecimal());
            Assert.Empty(reportData.GetProperty("Items").EnumerateArray());
            _saleRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(fromDateUtc, toDateExclusiveUtc, It.IsAny<CancellationToken>()),
                Times.Once);
            _salesReturnRepoMock.Verify(
                repository => repository.GetCompletedBySaleDateRangeAsync(
                    It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Theory]
        [InlineData("history")]
        [InlineData("date-range")]
        [InlineData("customer-summary")]
        public async Task SalesDateRangeReports_ReversedDates_ThrowBeforeQuerying(string reportType)
        {
            var service = CreateService();
            var fromDate = new DateTime(2026, 11, 2);
            var toDate = new DateTime(2026, 11, 1);

            var exception = await Assert.ThrowsAsync<ArgumentException>(
                () => reportType switch
                {
                    "history" => service.GenerateSalesHistoryReportAsync(null, fromDate, toDate),
                    "date-range" => service.GenerateSalesByDateRangeAsync(fromDate, toDate),
                    "customer-summary" => service.GenerateSalesSummaryByCustomerAsync(fromDate, toDate),
                    _ => throw new InvalidOperationException($"Unknown report type '{reportType}'.")
                });

            Assert.Equal("toDate", exception.ParamName);
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _saleRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Theory]
        [InlineData("history")]
        [InlineData("date-range")]
        [InlineData("customer-summary")]
        public async Task SalesDateRangeReports_MaximumEndDate_ThrowBeforeNextDayOverflow(string reportType)
        {
            var service = CreateService();
            var fromDate = new DateTime(9999, 12, 30);
            var toDate = DateTime.MaxValue.Date;

            var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
                () => reportType switch
                {
                    "history" => service.GenerateSalesHistoryReportAsync(null, fromDate, toDate),
                    "date-range" => service.GenerateSalesByDateRangeAsync(fromDate, toDate),
                    "customer-summary" => service.GenerateSalesSummaryByCustomerAsync(fromDate, toDate),
                    _ => throw new InvalidOperationException($"Unknown report type '{reportType}'.")
                });

            Assert.Equal("toDate", exception.ParamName);
            _saleRepoMock.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _saleRepoMock.Verify(
                repository => repository.GetBySaleDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateCustomerOutstandingReportAsync_AggregatesAllCustomerLedgerRows()
        {
            const int customerId = 17;
            var asOfDate = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            _customerOutstandingRepoMock
                .Setup(repository => repository.GetByCustomerIdAsync(customerId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new CustomerOutstanding
                    {
                        Id = 101,
                        CustomerId = customerId,
                        SaleId = 41,
                        TransactionDate = new DateTime(2026, 11, 10),
                        DebitAmount = 100m,
                        CreditAmount = 25m,
                        Balance = 75m,
                        Description = "Invoice 41",
                        Status = "Open"
                    },
                    new CustomerOutstanding
                    {
                        Id = 102,
                        CustomerId = customerId,
                        SaleId = 42,
                        TransactionDate = new DateTime(2026, 11, 12),
                        DebitAmount = 50m,
                        CreditAmount = 10m,
                        Balance = 40m,
                        Description = "Invoice 42",
                        Status = "Open"
                    },
                    new CustomerOutstanding
                    {
                        Id = 103,
                        CustomerId = customerId,
                        SaleId = 43,
                        TransactionDate = new DateTime(2026, 12, 1),
                        DebitAmount = 30m,
                        CreditAmount = 5m,
                        Balance = 25m,
                        Description = "Invoice 43",
                        Status = "Open"
                    }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateCustomerOutstandingReportAsync(customerId, asOfDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(customerId, reportData.GetProperty("CustomerId").GetInt32());
            Assert.Equal(asOfDate, reportData.GetProperty("AsOfDate").GetDateTime());
            Assert.Equal(asOfDate, reportData.GetProperty("RequestedReportDate").GetDateTime());
            Assert.Equal("Requested report date only; it does not filter ledger rows.", reportData.GetProperty("RequestedReportDateMeaning").GetString());
            Assert.Equal("Current ledger values at report generation, including all active rows regardless of transaction date; not a historical snapshot as of the requested report date.", reportData.GetProperty("BalanceBasis").GetString());
            Assert.Equal(140m, reportData.GetProperty("OutstandingBalance").GetDecimal());
            Assert.Equal(180m, reportData.GetProperty("TotalDebit").GetDecimal());
            Assert.Equal(40m, reportData.GetProperty("TotalCredit").GetDecimal());
            Assert.Equal("Invoice 41 | Invoice 42 | Invoice 43", reportData.GetProperty("Description").GetString());
            var items = reportData.GetProperty("Items");
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal(41, items[0].GetProperty("SaleId").GetInt32());
            Assert.Equal(42, items[1].GetProperty("SaleId").GetInt32());
            Assert.Equal(43, items[2].GetProperty("SaleId").GetInt32());
            Assert.True(items[2].GetProperty("TransactionDate").GetDateTime() > reportData.GetProperty("RequestedReportDate").GetDateTime());
            _customerOutstandingRepoMock.Verify(
                repository => repository.GetByCustomerIdAsync(customerId, It.IsAny<CancellationToken>()),
                Times.Once);
            _customerOutstandingRepoMock.Verify(
                repository => repository.GetByIdAsync(customerId, It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    customerId,
                    "GenerateCustomerOutstandingReport",
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    $"Generated customer outstanding report for customer {customerId}; requested report date {asOfDate:yyyy-MM-dd}. Balance reflects current ledger values and is not a historical snapshot.",
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GenerateSupplierOutstandingReportAsync_AggregatesAllSupplierLedgerRows()
        {
            const int supplierId = 23;
            var asOfDate = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
            _supplierOutstandingRepoMock
                .Setup(repository => repository.GetBySupplierIdAsync(supplierId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new SupplierOutstanding
                    {
                        Id = 201,
                        SupplierId = supplierId,
                        PurchaseId = 51,
                        TransactionDate = new DateTime(2026, 11, 10),
                        DebitAmount = 20m,
                        CreditAmount = 100m,
                        Balance = 80m,
                        Description = "Purchase 51",
                        Status = "Open"
                    },
                    new SupplierOutstanding
                    {
                        Id = 202,
                        SupplierId = supplierId,
                        PurchaseId = 52,
                        TransactionDate = new DateTime(2026, 11, 12),
                        DebitAmount = 10m,
                        CreditAmount = 50m,
                        Balance = 40m,
                        Description = "Purchase 52",
                        Status = "Open"
                    },
                    new SupplierOutstanding
                    {
                        Id = 203,
                        SupplierId = supplierId,
                        PurchaseId = 53,
                        TransactionDate = new DateTime(2026, 12, 1),
                        DebitAmount = 5m,
                        CreditAmount = 25m,
                        Balance = 20m,
                        Description = "Purchase 53",
                        Status = "Open"
                    }
                });

            var service = CreateService();

            var reportBytes = await service.GenerateSupplierOutstandingReportAsync(supplierId, asOfDate);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(reportBytes));
            var reportData = report.RootElement;
            Assert.Equal(supplierId, reportData.GetProperty("SupplierId").GetInt32());
            Assert.Equal(asOfDate, reportData.GetProperty("AsOfDate").GetDateTime());
            Assert.Equal(asOfDate, reportData.GetProperty("RequestedReportDate").GetDateTime());
            Assert.Equal("Requested report date only; it does not filter ledger rows.", reportData.GetProperty("RequestedReportDateMeaning").GetString());
            Assert.Equal("Current ledger values at report generation, including all active rows regardless of transaction date; not a historical snapshot as of the requested report date.", reportData.GetProperty("BalanceBasis").GetString());
            Assert.Equal(140m, reportData.GetProperty("OutstandingBalance").GetDecimal());
            Assert.Equal(35m, reportData.GetProperty("TotalDebit").GetDecimal());
            Assert.Equal(175m, reportData.GetProperty("TotalCredit").GetDecimal());
            Assert.Equal("Purchase 51 | Purchase 52 | Purchase 53", reportData.GetProperty("Description").GetString());
            var items = reportData.GetProperty("Items");
            Assert.Equal(3, items.GetArrayLength());
            Assert.Equal(51, items[0].GetProperty("PurchaseId").GetInt32());
            Assert.Equal(52, items[1].GetProperty("PurchaseId").GetInt32());
            Assert.Equal(53, items[2].GetProperty("PurchaseId").GetInt32());
            Assert.True(items[2].GetProperty("TransactionDate").GetDateTime() > reportData.GetProperty("RequestedReportDate").GetDateTime());
            _supplierOutstandingRepoMock.Verify(
                repository => repository.GetBySupplierIdAsync(supplierId, It.IsAny<CancellationToken>()),
                Times.Once);
            _supplierOutstandingRepoMock.Verify(
                repository => repository.GetByIdAsync(supplierId, It.IsAny<CancellationToken>()),
                Times.Never);
            _auditServiceMock.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    supplierId,
                    "GenerateSupplierOutstandingReport",
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    $"Generated supplier outstanding report for supplier {supplierId}; requested report date {asOfDate:yyyy-MM-dd}. Balance reflects current ledger values and is not a historical snapshot.",
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }
    }
}
