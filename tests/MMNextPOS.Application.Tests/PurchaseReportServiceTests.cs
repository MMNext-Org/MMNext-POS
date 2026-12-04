using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class PurchaseReportServiceTests
    {
        private readonly Mock<IReportMenusRepository> _reportMenuRepo = new();
        private readonly Mock<IPurchaseRepository> _purchaseRepo = new();
        private readonly Mock<IPurchaseDetailRepository> _purchaseDetailRepo = new();
        private readonly Mock<IPurchaseReturnRepository> _purchaseReturnRepo = new();
        private readonly Mock<IPurchaseReturnDetailRepository> _purchaseReturnDetailRepo = new();
        private readonly Mock<IProductRepository> _productRepo = new();
        private readonly Mock<IPaymentRepository> _paymentRepo = new();
        private readonly Mock<IAuditService> _auditService = new();
        private readonly Mock<IUserSession> _userSession = new();
        private readonly Mock<IMenuRoleService> _menuRoleService = new();

        public PurchaseReportServiceTests()
        {
            _userSession.SetupGet(session => session.IsAuthenticated).Returns(true);
            _userSession.SetupGet(session => session.Roles).Returns(new[] { new Role { Id = 42 } });
            _reportMenuRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new ReportMenus { Code = "PURCHASE_RETURN", IsReport = true } });
            _menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new MenuRole { RoleId = 42, MenuCode = "PURCHASE_RETURN", CanView = true } });
            _auditService
                .Setup(audit => audit.LogAsync(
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
        }

        [Fact]
        public async Task PurchaseDateRangeReports_DateOnlyEndDate_IncludesWholeEndDateButNotNextDay()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = fromDate;
            var purchases = new[]
            {
                new Purchase { Id = 1, InvoiceNo = "PUR-BEFORE", PurchaseDate = fromDate.AddTicks(-1), SupplierId = 7, TotalAmount = 100m },
                new Purchase { Id = 2, InvoiceNo = "PUR-START", PurchaseDate = fromDate, SupplierId = 7, TotalAmount = 10m },
                new Purchase { Id = 3, InvoiceNo = "PUR-LATER", PurchaseDate = fromDate.AddHours(15), SupplierId = 7, TotalAmount = 20m },
                new Purchase { Id = 4, InvoiceNo = "PUR-NEXT-DAY", PurchaseDate = fromDate.AddDays(1), SupplierId = 7, TotalAmount = 40m }
            };
            _purchaseRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchases);
            _purchaseDetailRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseDetail { PurchaseId = 1, ProductId = 57, Quantity = 10, LineTotal = 100m },
                    new PurchaseDetail { PurchaseId = 2, ProductId = 57, Quantity = 1, LineTotal = 10m },
                    new PurchaseDetail { PurchaseId = 3, ProductId = 57, Quantity = 2, LineTotal = 20m },
                    new PurchaseDetail { PurchaseId = 4, ProductId = 57, Quantity = 4, LineTotal = 40m }
                });
            _productRepo
                .Setup(repository => repository.GetByIdAsync(57, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 57, Name = "Widget" });

            var service = CreateService();

            using var history = JsonDocument.Parse(Encoding.UTF8.GetString(
                await service.GeneratePurchaseHistoryReportAsync(7, fromDate, toDate)));
            Assert.Equal(2, history.RootElement.GetProperty("TotalPurchases").GetInt32());
            Assert.Equal(30m, history.RootElement.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(new[] { "PUR-LATER", "PUR-START" }, GetPurchaseInvoiceNumbers(history.RootElement));

            using var dateRange = JsonDocument.Parse(Encoding.UTF8.GetString(
                await service.GeneratePurchaseByDateRangeAsync(fromDate, toDate)));
            Assert.Equal(2, dateRange.RootElement.GetProperty("TotalPurchases").GetInt32());
            Assert.Equal(30m, dateRange.RootElement.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(new[] { "PUR-LATER", "PUR-START" }, GetPurchaseInvoiceNumbers(dateRange.RootElement));

            using var productSummary = JsonDocument.Parse(Encoding.UTF8.GetString(
                await service.GeneratePurchaseSummaryByProductAsync(fromDate, toDate)));
            var product = Assert.Single(productSummary.RootElement.GetProperty("Items").EnumerateArray());
            Assert.Equal(3, product.GetProperty("TotalQuantity").GetInt32());
            Assert.Equal(30m, product.GetProperty("TotalAmount").GetDecimal());

            using var vendorSummary = JsonDocument.Parse(Encoding.UTF8.GetString(
                await service.GeneratePurchaseSummaryByVendorAsync(7, fromDate, toDate)));
            var vendor = Assert.Single(vendorSummary.RootElement.GetProperty("Items").EnumerateArray());
            Assert.Equal(2, vendor.GetProperty("TotalPurchases").GetInt32());
            Assert.Equal(30m, vendor.GetProperty("TotalAmount").GetDecimal());
        }

        [Fact]
        public async Task GeneratePurchaseByDateRangeAsync_ExplicitTimeToDate_UsesExactInclusiveBoundary()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = new DateTime(2026, 12, 10, 15, 30, 0);
            _purchaseRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new Purchase { Id = 1, InvoiceNo = "PUR-BEFORE", PurchaseDate = toDate.AddTicks(-1), TotalAmount = 10m },
                    new Purchase { Id = 2, InvoiceNo = "PUR-AT", PurchaseDate = toDate, TotalAmount = 20m },
                    new Purchase { Id = 3, InvoiceNo = "PUR-AFTER", PurchaseDate = toDate.AddTicks(1), TotalAmount = 40m }
                });

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePurchaseByDateRangeAsync(fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(2, reportData.GetProperty("TotalPurchases").GetInt32());
            Assert.Equal(30m, reportData.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(new[] { "PUR-AT", "PUR-BEFORE" }, GetPurchaseInvoiceNumbers(reportData));
        }

        [Fact]
        public async Task GeneratePurchaseReturnReportAsync_UnauthenticatedUser_IsRejectedBeforeDataOrAuditAccess()
        {
            const int returnId = 12;
            _userSession.SetupGet(session => session.IsAuthenticated).Returns(false);

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => CreateService().GeneratePurchaseReturnReportAsync(returnId));

            Assert.Contains("PURCHASE_RETURN", exception.Message);
            _reportMenuRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _menuRoleService.Verify(
                service => service.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _purchaseReturnRepo.Verify(
                repository => repository.GetByIdAsync(returnId, It.IsAny<CancellationToken>()),
                Times.Never);
            _purchaseReturnDetailRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    returnId,
                    "GeneratePurchaseReturnReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GeneratePurchaseReturnReportAsync_WithoutCanViewGrant_IsRejectedBeforeDataOrAuditAccess()
        {
            const int returnId = 12;
            _menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<MenuRole>());

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => CreateService().GeneratePurchaseReturnReportAsync(returnId));

            Assert.Contains("PURCHASE_RETURN", exception.Message);
            _purchaseReturnRepo.Verify(
                repository => repository.GetByIdAsync(returnId, It.IsAny<CancellationToken>()),
                Times.Never);
            _purchaseReturnDetailRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _productRepo.Verify(
                repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    returnId,
                    "GeneratePurchaseReturnReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GeneratePurchaseReturnReportAsync_ExistingReturn_UsesPersistedHeaderAndLineValues()
        {
            var returnDate = new DateTime(2026, 11, 29, 14, 25, 0, DateTimeKind.Unspecified);
            var purchaseReturn = new PurchaseReturn
            {
                Id = 12,
                ReturnNo = "PR-2026-000012",
                PurchaseId = 81,
                SupplierId = 24,
                ReturnDate = returnDate,
                TotalAmount = 41.13m,
                Reason = "Damaged packaging",
                Notes = "Supplier pickup pending",
                Status = "PartiallyReceived"
            };
            var returnDetail = new PurchaseReturnDetail
            {
                Id = 33,
                PurchaseReturnId = purchaseReturn.Id,
                ProductId = 57,
                Quantity = 4,
                ReceivedQuantity = 3,
                UnitPrice = 9.99m,
                LineTotal = 36.42m,
                Notes = "One carton still outstanding"
            };

            _purchaseReturnRepo
                .Setup(repository => repository.GetByIdAsync(purchaseReturn.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchaseReturn);
            _purchaseReturnDetailRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { returnDetail });
            _productRepo
                .Setup(repository => repository.GetByIdAsync(returnDetail.ProductId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = returnDetail.ProductId, Name = "Learning tablet" });

            var service = CreateService();
            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await service.GeneratePurchaseReturnReportAsync(purchaseReturn.Id)));
            var reportData = report.RootElement;

            Assert.Equal("ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာ", reportData.GetProperty("ReportTitle").GetString());
            Assert.Equal(purchaseReturn.ReturnNo, reportData.GetProperty("ReturnNo").GetString());
            Assert.Equal(returnDate, reportData.GetProperty("ReturnDate").GetDateTime());
            Assert.Equal(purchaseReturn.PurchaseId, reportData.GetProperty("PurchaseId").GetInt32());
            Assert.Equal(purchaseReturn.SupplierId, reportData.GetProperty("SupplierId").GetInt32());
            Assert.Equal(purchaseReturn.TotalAmount, reportData.GetProperty("TotalAmount").GetDecimal());
            Assert.Equal(purchaseReturn.Reason, reportData.GetProperty("Reason").GetString());
            Assert.Equal(purchaseReturn.Notes, reportData.GetProperty("Notes").GetString());
            Assert.Equal(purchaseReturn.Status, reportData.GetProperty("Status").GetString());

            var lineItems = reportData.GetProperty("LineItems");
            Assert.Equal(1, lineItems.GetArrayLength());
            Assert.Equal(returnDetail.ProductId, lineItems[0].GetProperty("ProductId").GetInt32());
            Assert.Equal("Learning tablet", lineItems[0].GetProperty("ProductName").GetString());
            Assert.Equal(returnDetail.Quantity, lineItems[0].GetProperty("Quantity").GetInt32());
            Assert.Equal(returnDetail.ReceivedQuantity, lineItems[0].GetProperty("ReceivedQuantity").GetInt32());
            Assert.Equal(returnDetail.UnitPrice, lineItems[0].GetProperty("UnitPrice").GetDecimal());
            Assert.Equal(returnDetail.LineTotal, lineItems[0].GetProperty("LineTotal").GetDecimal());
            Assert.NotEqual(returnDetail.Quantity * returnDetail.UnitPrice, lineItems[0].GetProperty("LineTotal").GetDecimal());
            Assert.Equal(returnDetail.Notes, lineItems[0].GetProperty("Notes").GetString());

            _purchaseReturnRepo.Verify(
                repository => repository.GetByIdAsync(purchaseReturn.Id, It.IsAny<CancellationToken>()),
                Times.Once);
            _purchaseReturnDetailRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _reportMenuRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _menuRoleService.Verify(
                service => service.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Once);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    purchaseReturn.Id,
                    "GeneratePurchaseReturnReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GeneratePurchaseReturnReportAsync_MissingReturn_ThrowsInsteadOfReturningZeroReport()
        {
            const int missingReturnId = 404;
            _purchaseReturnRepo
                .Setup(repository => repository.GetByIdAsync(missingReturnId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((PurchaseReturn?)null);

            var exception = await Assert.ThrowsAsync<KeyNotFoundException>(
                () => CreateService().GeneratePurchaseReturnReportAsync(missingReturnId));

            Assert.Equal($"ဝယ်ယူပြန်အပ်မှု {missingReturnId} မတွေ့ပါ။", exception.Message);
            _purchaseReturnDetailRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _productRepo.Verify(
                repository => repository.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()),
                Times.Never);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    missingReturnId,
                    "GeneratePurchaseReturnReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GeneratePurchaseReturnSummaryAsync_WithoutCanViewGrant_IsRejectedBeforeDataOrAuditAccess()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<MenuRole>());

            var exception = await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => CreateService().GeneratePurchaseReturnSummaryAsync(fromDate, toDate));

            Assert.Contains("PURCHASE_RETURN", exception.Message);
            _purchaseReturnRepo.Verify(
                repository => repository.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    0,
                    "GeneratePurchaseReturnSummaryReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task GeneratePurchaseReturnSummaryAsync_ExcludesCancelledReturnsAndDoesNotClaimRefundSettlement()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            _purchaseReturnRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseReturn { Id = 1, ReturnNo = "PR-1", ReturnDate = new DateTime(2026, 11, 5), TotalAmount = 11m, Status = "Active" },
                    new PurchaseReturn { Id = 2, ReturnNo = "PR-2", ReturnDate = new DateTime(2026, 11, 8), TotalAmount = 22m, Status = "Received" },
                    new PurchaseReturn { Id = 3, ReturnNo = "PR-3", ReturnDate = new DateTime(2026, 11, 9), TotalAmount = 99m, Status = "Cancelled" }
                });

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePurchaseReturnSummaryAsync(fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(2, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(33m, reportData.GetProperty("TotalReturnDocumentAmount").GetDecimal());
            Assert.Contains("Not tracked", reportData.GetProperty("RefundSettlementStatus").GetString());
            Assert.False(reportData.TryGetProperty("TotalRefunded", out _));
            var items = reportData.GetProperty("Items");
            Assert.Equal(2, items.GetArrayLength());
            Assert.All(items.EnumerateArray(), item =>
            {
                Assert.NotEqual("Cancelled", item.GetProperty("Status").GetString());
                Assert.True(item.TryGetProperty("ReturnDocumentAmount", out _));
                Assert.False(item.TryGetProperty("TotalAmount", out _));
            });
        }

        [Fact]
        public async Task GeneratePurchaseReturnSummaryAsync_DateOnlyToDate_IncludesTheWholeEndDateButNotTheNextDay()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = new DateTime(2026, 12, 10);
            _purchaseReturnRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseReturn { Id = 1, ReturnNo = "PR-MIDNIGHT", ReturnDate = toDate, TotalAmount = 10m, Status = "Active" },
                    new PurchaseReturn { Id = 2, ReturnNo = "PR-LATER", ReturnDate = toDate.AddHours(14), TotalAmount = 20m, Status = "Received" },
                    new PurchaseReturn { Id = 3, ReturnNo = "PR-NEXT-DAY", ReturnDate = toDate.AddDays(1), TotalAmount = 40m, Status = "Active" }
                });

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePurchaseReturnSummaryAsync(fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(2, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(30m, reportData.GetProperty("TotalReturnDocumentAmount").GetDecimal());
            Assert.Equal(
                new[] { "PR-MIDNIGHT", "PR-LATER" },
                GetReturnNumbers(reportData));
        }

        [Fact]
        public async Task GeneratePurchaseReturnSummaryAsync_ExplicitTimeToDate_UsesTheExactInclusiveBoundary()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = new DateTime(2026, 12, 10, 15, 30, 0);
            _purchaseReturnRepo
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseReturn { Id = 1, ReturnNo = "PR-BEFORE", ReturnDate = toDate.AddTicks(-1), TotalAmount = 10m, Status = "Active" },
                    new PurchaseReturn { Id = 2, ReturnNo = "PR-AT-BOUNDARY", ReturnDate = toDate, TotalAmount = 20m, Status = "Active" },
                    new PurchaseReturn { Id = 3, ReturnNo = "PR-AFTER", ReturnDate = toDate.AddTicks(1), TotalAmount = 40m, Status = "Active" }
                });

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePurchaseReturnSummaryAsync(fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(2, reportData.GetProperty("TotalReturns").GetInt32());
            Assert.Equal(30m, reportData.GetProperty("TotalReturnDocumentAmount").GetDecimal());
            Assert.Equal(
                new[] { "PR-BEFORE", "PR-AT-BOUNDARY" },
                GetReturnNumbers(reportData));
        }

        [Fact]
        public async Task GeneratePaymentRegisterReportAsync_DateOnlyEnd_FiltersCustomerAndSeparatesLedgerStatuses()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = fromDate;
            var endOfDate = toDate.AddDays(1).AddTicks(-1);
            using var cancellationSource = new CancellationTokenSource();
            var cancellationToken = cancellationSource.Token;
            var payments = new[]
            {
                new Payment { Id = 1, PaymentNo = "PAY-COMPLETED", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(9), Amount = 200m, Method = "Cash", Status = "Completed" },
                new Payment { Id = 2, PaymentNo = "PAY-CLEARED", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(10), Amount = 50m, Method = "Card", Status = "Cleared" },
                new Payment { Id = 3, PaymentNo = "PAY-REVERSAL", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(11), Amount = -30m, Method = "Cash", Status = "Reversed" },
                new Payment { Id = 4, PaymentNo = "PAY-PENDING", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(12), Amount = 25m, Method = "Cash", Status = "Pending" },
                new Payment { Id = 5, PaymentNo = "PAY-CANCELLED", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(13), Amount = 100m, Method = "Cheque", Status = "Cancelled" },
                new Payment { Id = 6, PaymentNo = "PAY-OTHER-CUSTOMER", PaymentType = "Customer", CustomerId = 8, PaymentDate = fromDate.AddHours(14), Amount = 900m, Method = "Cash", Status = "Completed" }
            };
            _paymentRepo
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, endOfDate, cancellationToken))
                .ReturnsAsync(payments);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePaymentRegisterReportAsync(7, null, fromDate, toDate, cancellationToken)));
            var reportData = report.RootElement;

            Assert.Equal(5, reportData.GetProperty("TotalPayments").GetInt32());
            Assert.Equal(2, reportData.GetProperty("PostedPaymentCount").GetInt32());
            Assert.Equal(250m, reportData.GetProperty("CustomerPostedAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("SupplierPostedAmount").GetDecimal());
            Assert.Equal(1, reportData.GetProperty("ReversalEntryCount").GetInt32());
            Assert.Equal(-30m, reportData.GetProperty("CustomerReversalCashEffect").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("SupplierReversalCashEffect").GetDecimal());
            Assert.Equal(1, reportData.GetProperty("PendingPaymentCount").GetInt32());
            Assert.Equal(25m, reportData.GetProperty("CustomerPendingAmount").GetDecimal());
            Assert.Equal(0m, reportData.GetProperty("SupplierPendingAmount").GetDecimal());
            Assert.Equal(220m, reportData.GetProperty("NetCashMovement").GetDecimal());
            Assert.False(reportData.TryGetProperty("TotalPostedAmount", out _));
            Assert.False(reportData.TryGetProperty("TotalReversedAmount", out _));
            Assert.False(reportData.TryGetProperty("PendingAmount", out _));
            Assert.False(reportData.TryGetProperty("NetLedgerAmount", out _));
            Assert.Contains("full end calendar date", reportData.GetProperty("DateRangeEndMeaning").GetString());
            Assert.Equal(new[] { 1, 2, 3, 4, 5 }, GetPaymentIds(reportData));
            Assert.Equal(-30m, reportData.GetProperty("Entries")[2].GetProperty("Amount").GetDecimal());
            Assert.Equal("PAY-CANCELLED", reportData.GetProperty("Entries")[4].GetProperty("PaymentNo").GetString());

            _paymentRepo.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, endOfDate, cancellationToken),
                Times.Once);
            _auditService.Verify(
                audit => audit.LogAsync(
                    nameof(PurchaseReportService),
                    0,
                    "GeneratePaymentRegisterReport",
                    null,
                    null,
                    1,
                    "System",
                    It.IsAny<string>(),
                    cancellationToken),
                Times.Once);
        }

        [Fact]
        public async Task GeneratePaymentRegisterReportAsync_SeparatesCustomerAndSupplierCashEffects()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = fromDate;
            var payments = new[]
            {
                new Payment { Id = 1, PaymentNo = "CUSTOMER-POSTED", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(9), Amount = 200m, Status = "Completed" },
                new Payment { Id = 2, PaymentNo = "CUSTOMER-REVERSAL", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(10), Amount = -30m, Status = "Reversed" },
                new Payment { Id = 3, PaymentNo = "SUPPLIER-POSTED", PaymentType = "Supplier", SupplierId = 9, PaymentDate = fromDate.AddHours(11), Amount = 120m, Status = "Completed" },
                new Payment { Id = 4, PaymentNo = "SUPPLIER-REVERSAL", PaymentType = "Supplier", SupplierId = 9, PaymentDate = fromDate.AddHours(12), Amount = -20m, Status = "Reversed" },
                new Payment { Id = 5, PaymentNo = "CUSTOMER-PENDING", PaymentType = "Customer", CustomerId = 7, PaymentDate = fromDate.AddHours(13), Amount = 25m, Status = "Pending" },
                new Payment { Id = 6, PaymentNo = "SUPPLIER-PENDING", PaymentType = "Supplier", SupplierId = 9, PaymentDate = fromDate.AddHours(14), Amount = 10m, Status = "Pending" }
            };
            _paymentRepo
                .Setup(repository => repository.GetByDateRangeAsync(
                    fromDate,
                    fromDate.AddDays(1).AddTicks(-1),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(payments);

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePaymentRegisterReportAsync(null, null, fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(2, reportData.GetProperty("PostedPaymentCount").GetInt32());
            Assert.Equal(200m, reportData.GetProperty("CustomerPostedAmount").GetDecimal());
            Assert.Equal(120m, reportData.GetProperty("SupplierPostedAmount").GetDecimal());
            Assert.Equal(-30m, reportData.GetProperty("CustomerReversalCashEffect").GetDecimal());
            Assert.Equal(20m, reportData.GetProperty("SupplierReversalCashEffect").GetDecimal());
            Assert.Equal(2, reportData.GetProperty("PendingPaymentCount").GetInt32());
            Assert.Equal(25m, reportData.GetProperty("CustomerPendingAmount").GetDecimal());
            Assert.Equal(10m, reportData.GetProperty("SupplierPendingAmount").GetDecimal());
            Assert.Equal(70m, reportData.GetProperty("NetCashMovement").GetDecimal());
            Assert.Contains("Positive means net cash inflow", reportData.GetProperty("NetCashMovementMeaning").GetString());
        }

        [Fact]
        public async Task GeneratePaymentRegisterReportAsync_ExplicitTimeEnd_UsesExactInclusiveBoundary()
        {
            var fromDate = new DateTime(2026, 12, 10);
            var toDate = new DateTime(2026, 12, 10, 15, 30, 0);
            var payment = new Payment
            {
                Id = 1,
                PaymentNo = "PAY-AT-BOUNDARY",
                PaymentDate = toDate,
                Amount = 10m,
                Status = "Cleared"
            };
            _paymentRepo
                .Setup(repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { payment });

            using var report = JsonDocument.Parse(Encoding.UTF8.GetString(
                await CreateService().GeneratePaymentRegisterReportAsync(null, null, fromDate, toDate)));
            var reportData = report.RootElement;

            Assert.Equal(1, reportData.GetProperty("TotalPayments").GetInt32());
            Assert.Contains("exact end timestamp", reportData.GetProperty("DateRangeEndMeaning").GetString());
            Assert.Equal(payment.PaymentNo, reportData.GetProperty("Entries")[0].GetProperty("PaymentNo").GetString());
            _paymentRepo.Verify(
                repository => repository.GetByDateRangeAsync(fromDate, toDate, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GeneratePaymentRegisterReportAsync_ReversedRange_RejectsBeforeRepositoryRead()
        {
            var fromDate = new DateTime(2026, 12, 11);
            var toDate = new DateTime(2026, 12, 10);

            await Assert.ThrowsAsync<ArgumentException>(() =>
                CreateService().GeneratePaymentRegisterReportAsync(null, null, fromDate, toDate));

            _paymentRepo.Verify(
                repository => repository.GetByDateRangeAsync(
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
            _auditService.Verify(
                audit => audit.LogAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    "GeneratePaymentRegisterReport",
                    It.IsAny<object?>(),
                    It.IsAny<object?>(),
                    It.IsAny<int?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public void AddApplication_RegistersPurchaseReportServiceWithoutDatabaseAccess()
        {
            var services = new ServiceCollection();
            services.AddApplication(new ConfigurationBuilder().Build());
            services.AddSingleton<IReportMenusRepository>(_reportMenuRepo.Object);
            services.AddSingleton<IPurchaseRepository>(_purchaseRepo.Object);
            services.AddSingleton<IPurchaseDetailRepository>(_purchaseDetailRepo.Object);
            services.AddSingleton<IPurchaseReturnRepository>(_purchaseReturnRepo.Object);
            services.AddSingleton<IPurchaseReturnDetailRepository>(_purchaseReturnDetailRepo.Object);
            services.AddSingleton<IProductRepository>(_productRepo.Object);
            services.AddSingleton<IPaymentRepository>(_paymentRepo.Object);
            services.AddSingleton<IAuditService>(_auditService.Object);
            services.AddSingleton<IUserSession>(_userSession.Object);
            services.AddSingleton<IMenuRoleService>(_menuRoleService.Object);

            using var provider = services.BuildServiceProvider();
            using var scope = provider.CreateScope();

            Assert.IsType<PurchaseReportService>(scope.ServiceProvider.GetRequiredService<IPurchaseReportService>());
        }

        private PurchaseReportService CreateService() => new(
            _reportMenuRepo.Object,
            _purchaseRepo.Object,
            _purchaseDetailRepo.Object,
            _purchaseReturnRepo.Object,
            _purchaseReturnDetailRepo.Object,
            _productRepo.Object,
            _paymentRepo.Object,
            _auditService.Object,
            _userSession.Object,
            _menuRoleService.Object);

        private static int[] GetPaymentIds(JsonElement reportData) =>
            reportData.GetProperty("Entries")
                .EnumerateArray()
                .Select(payment => payment.GetProperty("PaymentId").GetInt32())
                .ToArray();

        private static string[] GetPurchaseInvoiceNumbers(JsonElement reportData) =>
            reportData.GetProperty("Purchases")
                .EnumerateArray()
                .Select(purchase => purchase.GetProperty("InvoiceNo").GetString()!)
                .ToArray();

        private static string[] GetReturnNumbers(JsonElement reportData) =>
            reportData.GetProperty("Items")
                .EnumerateArray()
                .Select(item => item.GetProperty("ReturnNo").GetString()!)
                .ToArray();
    }
}
