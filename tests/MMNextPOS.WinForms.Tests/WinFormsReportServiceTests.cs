using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DevExpress.XtraReports.UI;
using Microsoft.Extensions.DependencyInjection;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure.Repositories;
using MMNextPOS.WinForms.Reports;
using MMNextPOS.WinForms.Services;
using Moq;
using Xunit;
using StarReorderReportView = MMNextPOS.WinForms.Reports.StarReorderReport;

namespace MMNextPOS.WinForms.Tests
{
    public sealed class WinFormsReportServiceTests
    {
        private static WinFormsReportService CreateService(
            IServiceProvider serviceProvider,
            IReadOnlyList<ReportMenus>? menus = null,
            IUserSession? userSession = null,
            IReadOnlyList<MenuRole>? menuRoles = null)
        {
            var reportMenuRepository = new Mock<IReportMenusRepository>();
            reportMenuRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(menus ?? Array.Empty<ReportMenus>());

            var roleId = userSession?.Roles.FirstOrDefault()?.Id ?? 1;
            var rolePermissions = menuRoles ?? new[]
            {
                "SALE_RECEIPT",
                "SALE_INVOICE",
                "SALE_HISTORY",
                "DAILY_SALE_SUMMARY",
                "PURCHASE_INVOICE",
                "PURCHASE_RETURN",
                "PROFIT_LOSS",
                "STAR_REORDER"
            }
                .Concat((menus ?? Array.Empty<ReportMenus>()).Where(menu => menu.IsReport).Select(menu => menu.Code))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(code => new MenuRole { RoleId = roleId, MenuCode = code, CanView = true })
                .ToArray();
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(rolePermissions);

            userSession ??= new UserSession
            {
                CurrentUser = new User { Id = 1, Username = "test-admin" },
                Roles = new[] { new Role { Id = 1, Code = "Admin" } }
            };

            return new WinFormsReportService(
                reportMenuRepository.Object,
                Mock.Of<IAuditService>(),
                serviceProvider,
                menuRoleService.Object,
                userSession);
        }

        [Fact]
        public async Task ReportMenuWrites_AuditAuthenticatedSessionActor()
        {
            const int actorId = 42;
            const string actorName = "leo";
            var existing = new ReportMenus { Id = 31, Code = "OLD_REPORT", Name = "Old report" };
            var created = new ReportMenus { Id = 41, Code = "NEW_REPORT", Name = "New report" };
            var repository = new Mock<IReportMenusRepository>();
            repository
                .Setup(repo => repo.AddAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(created);
            repository
                .Setup(repo => repo.GetByIdAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(existing);
            repository
                .Setup(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            repository
                .Setup(repo => repo.DeleteIfNotDeletedAsync(existing.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);

            var auditService = new Mock<IAuditService>();
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = actorId, Username = actorName }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                repository.Object,
                auditService.Object,
                serviceProvider,
                Mock.Of<IMenuRoleService>(),
                userSession);

            await service.AddReportMenuAsync(new ReportMenus { Code = created.Code, Name = created.Name });
            await service.UpdateReportMenuAsync(new ReportMenus { Id = existing.Id, Code = "UPDATED_REPORT", Name = "Updated report" });
            await service.DeleteReportMenuAsync(existing.Id);

            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), created.Id, "Create", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), existing.Id, "Update", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            auditService.Verify(audit => audit.LogAsync(
                nameof(ReportMenus), existing.Id, "Delete", It.IsAny<object>(), It.IsAny<object>(),
                actorId, actorName, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(existing.Id, It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.DeleteAsync(existing.Id, It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task UpdateReportMenuAsync_MenuDeletedAfterLookup_DoesNotResurrectOrAudit()
        {
            const int menuId = 82;
            var repository = new Mock<IReportMenusRepository>();
            repository.Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = menuId, Code = "ACTIVE", Name = "Active before concurrent delete" });
            repository.Setup(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var auditService = new Mock<IAuditService>();
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                repository.Object, auditService.Object, serviceProvider, Mock.Of<IMenuRoleService>(), new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateReportMenuAsync(
                new ReportMenus { Id = menuId, Code = "STALE", Name = "Stale edit" }));

            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.UpdateAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task UpdateReportMenuAsync_MissingOrDeletedMenu_DoesNotUpdateOrAudit(bool deleted)
        {
            const int menuId = 83;
            var repository = new Mock<IReportMenusRepository>();
            repository.Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(deleted ? new ReportMenus { Id = menuId, IsDeleted = true } : null);
            var auditService = new Mock<IAuditService>();
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                repository.Object, auditService.Object, serviceProvider, Mock.Of<IMenuRoleService>(), new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.UpdateReportMenuAsync(new ReportMenus { Id = menuId }));

            repository.Verify(repo => repo.UpdateIfNotDeletedAsync(It.IsAny<ReportMenus>(), It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteReportMenuAsync_MissingMenu_DoesNotDeleteOrAudit()
        {
            const int menuId = 84;
            var repository = new Mock<IReportMenusRepository>();
            repository.Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync((ReportMenus?)null);
            var auditService = new Mock<IAuditService>();
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                repository.Object, auditService.Object, serviceProvider, Mock.Of<IMenuRoleService>(), new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteReportMenuAsync(menuId));

            repository.Verify(repo => repo.DeleteAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task DeleteReportMenuAsync_MenuDeletedAfterLookup_DoesNotAuditSecondDelete()
        {
            const int menuId = 85;
            var repository = new Mock<IReportMenusRepository>();
            repository.Setup(repo => repo.GetByIdAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new ReportMenus { Id = menuId, Code = "ACTIVE", Name = "Active before concurrent delete" });
            repository.Setup(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(false);
            var auditService = new Mock<IAuditService>();
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                repository.Object, auditService.Object, serviceProvider, Mock.Of<IMenuRoleService>(), new UserSession());

            await Assert.ThrowsAsync<KeyNotFoundException>(() => service.DeleteReportMenuAsync(menuId));

            repository.Verify(repo => repo.DeleteIfNotDeletedAsync(menuId, It.IsAny<CancellationToken>()), Times.Once);
            repository.Verify(repo => repo.DeleteAsync(menuId, It.IsAny<CancellationToken>()), Times.Never);
            auditService.Verify(audit => audit.LogAsync(
                It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<object>(), It.IsAny<object>(),
                It.IsAny<int?>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task GenerateReportAsync_UnsupportedReport_FailsClosed()
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(serviceProvider);

            await Assert.ThrowsAsync<NotSupportedException>(() => service.GenerateReportAsync(
                "UNSUPPORTED_REPORT",
                new Dictionary<string, object>()));
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_SaleHistory_UsesSalesReportServiceAndDateRange()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            const string reportJson = """
                {
                  "FromDate": "2026-11-01T00:00:00Z",
                  "ToDate": "2026-11-30T00:00:00Z",
                  "TotalSales": 0,
                  "PostedSalesCount": 0,
                  "TotalRevenue": 0,
                  "Sales": []
                }
                """;
            var salesReportService = new Mock<ISalesReportService>();
            salesReportService
                .Setup(reportService => reportService.GenerateSalesHistoryReportAsync(
                    null,
                    fromDate,
                    toDate,
                    null,
                    null,
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Encoding.UTF8.GetBytes(reportJson));

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<ISalesReportService>(salesReportService.Object)
                .AddSingleton<IProductService>(Mock.Of<IProductService>())
                .AddSingleton<ICustomerService>(Mock.Of<ICustomerService>())
                .BuildServiceProvider();
            const int cashierRoleId = 17;
            var service = CreateService(
                serviceProvider,
                new[] { new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true } },
                new UserSession
                {
                    CurrentUser = new User { Id = 4, Username = "cashier" },
                    Roles = new[] { new Role { Id = cashierRoleId, Code = "Cashier" } }
                },
                new[] { new MenuRole { RoleId = cashierRoleId, MenuCode = "SALE_HISTORY", CanView = true } });

            using var report = await service.CreatePopulatedReportAsync(
                "SALE_HISTORY",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = new DateTime(2026, 11, 1, 16, 30, 0, DateTimeKind.Local),
                    ["DateTo"] = new DateTime(2026, 11, 30, 8, 15, 0, DateTimeKind.Local)
                });

            var historyReport = Assert.IsType<SaleHistoryReport>(report);
            Assert.Equal("rptSaleHistory", historyReport.Name);
            Assert.Contains("2026-11-01", Assert.IsType<XRLabel>(report.FindControl("SalesHistoryPeriodLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("2026-11-30", Assert.IsType<XRLabel>(report.FindControl("SalesHistoryPeriodLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("UTC", Assert.IsType<XRLabel>(report.FindControl("SalesHistoryPeriodLabel", true)).Text, StringComparison.Ordinal);
            Assert.Equal(
                "Total Transactions: 0",
                Assert.IsType<XRLabel>(report.FindControl("SalesHistoryTotalTransactionsLabel", true)).Text);
            Assert.Contains(
                "0",
                Assert.IsType<XRLabel>(report.FindControl("SalesHistoryPostedRevenueLabel", true)).Text,
                StringComparison.Ordinal);
            salesReportService.Verify(
                reportService => reportService.GenerateSalesHistoryReportAsync(
                    null,
                    fromDate,
                    toDate,
                    null,
                    null,
                    It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_CashierCannotCreateOrGenerateUnpermittedProfitLossReport()
        {
            const int cashierRoleId = 17;
            var menus = new[]
            {
                new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true },
                new ReportMenus { Code = "PROFIT_LOSS", Name = "Profit & Loss", IsReport = true }
            };
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 4, Username = "cashier" },
                Roles = new[] { new Role { Id = cashierRoleId, Code = "Cashier" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                menus,
                userSession,
                new[] { new MenuRole { RoleId = cashierRoleId, MenuCode = "SALE_HISTORY", CanView = true } });

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreatePopulatedReportAsync(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = new DateTime(2026, 11, 1),
                    ["DateTo"] = new DateTime(2026, 11, 30)
                }));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GenerateReportAsync(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = new DateTime(2026, 11, 1),
                    ["DateTo"] = new DateTime(2026, 11, 30)
                }));
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_MismatchedReportMenuMetadata_DoesNotGrantProfitLossOrQueryData()
        {
            const int cashierRoleId = 17;
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var menus = new[]
            {
                new ReportMenus { Code = "PROFIT_LOSS", Name = "Sale History", IsReport = true }
            };
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 4, Username = "cashier" },
                Roles = new[] { new Role { Id = cashierRoleId, Code = "CustomReportViewer" } }
            };
            var reportQuery = new Mock<IReportService>();
            reportQuery
                .Setup(query => query.GetProfitLossReportsAsync(
                    It.IsAny<int>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<StarProfitLossReport>());

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IReportService>(reportQuery.Object)
                .AddSingleton<ILocationService>(Mock.Of<ILocationService>())
                .BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                menus,
                userSession,
                new[] { new MenuRole { RoleId = cashierRoleId, MenuCode = "SALE_HISTORY", CanView = true } });

            var visibleReports = await service.GetReportMenusAsync(includeReportsOnly: true);
            Assert.Empty(visibleReports);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreatePopulatedReportAsync(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = fromDate,
                    ["DateTo"] = toDate,
                    ["LocationId"] = 0
                }));

            reportQuery.Verify(
                query => query.GetProfitLossReportsAsync(
                    It.IsAny<int>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task CustomReportWithBuiltInName_RequiresItsOwnMenuCodePermissionAndRoute()
        {
            const int roleId = 918;
            var reportMenu = new ReportMenus
            {
                Code = "CUSTOM_PNL",
                Name = "Sale History",
                ReportFileName = "custom-pnl.repx",
                IsReport = true
            };
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 48, Username = "custom-report-viewer" },
                Roles = new[] { new Role { Id = roleId, Code = "CustomReportViewer" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();

            var builtInGrantService = CreateService(
                serviceProvider,
                new[] { reportMenu },
                userSession,
                new[] { new MenuRole { RoleId = roleId, MenuCode = "SALE_HISTORY", CanView = true } });

            Assert.Empty(await builtInGrantService.GetReportMenusAsync(includeReportsOnly: true));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => builtInGrantService.CreatePopulatedReportAsync(
                "CUSTOM_PNL",
                new Dictionary<string, object>()));

            var customCodeGrantService = CreateService(
                serviceProvider,
                new[] { reportMenu },
                userSession,
                new[] { new MenuRole { RoleId = roleId, MenuCode = "CUSTOM_PNL", CanView = true } });

            Assert.Equal(
                "CUSTOM_PNL",
                Assert.Single(await customCodeGrantService.GetReportMenusAsync(includeReportsOnly: true)).Code);
            await Assert.ThrowsAsync<InvalidOperationException>(() => customCodeGrantService.CreatePopulatedReportAsync(
                "CUSTOM_PNL",
                new Dictionary<string, object>()));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customCodeGrantService.CreatePopulatedReportAsync(
                "SALE_HISTORY",
                new Dictionary<string, object>()));
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_SaleInvoiceByInvoiceNumber_UsesStoredInvoiceNumber()
        {
            const int saleId = 42;
            const string invoiceNumber = "INV-2026-000042";
            var sale = new Sale
            {
                Id = saleId,
                InvoiceNo = invoiceNumber,
                SaleDate = new DateTime(2026, 11, 28),
                TotalAmount = 12.50m,
                Status = "Completed"
            };

            var salesService = new Mock<ISalesService>();
            salesService.Setup(service => service.GetByIdAsync(saleId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);
            salesService.Setup(service => service.GetSaleDetailsAsync(saleId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SaleDetail>());
            salesService.Setup(service => service.GetPaymentHistoryBySaleAsync(saleId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Payment>());
            salesService.Setup(service => service.GetInvoicesBySaleAsync(saleId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<Invoice>());
            salesService.Setup(service => service.GetSalesReturnsBySaleAsync(saleId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<SalesReturn>());

            var saleRepository = new Mock<ISaleRepository>();
            saleRepository.Setup(repository => repository.GetByInvoiceNoAsync(invoiceNumber, It.IsAny<CancellationToken>()))
                .ReturnsAsync(sale);

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<ISalesService>(salesService.Object)
                .AddSingleton<IProductService>(Mock.Of<IProductService>())
                .AddSingleton<ICustomerService>(Mock.Of<ICustomerService>())
                .AddSingleton<ISettingService>(Mock.Of<ISettingService>())
                .AddSingleton<ITranslationService>(Mock.Of<ITranslationService>())
                .AddSingleton<ISaleRepository>(saleRepository.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "SALE_INVOICE",
                new Dictionary<string, object> { ["EntityCode"] = invoiceNumber });

            var invoiceReport = Assert.IsType<SaleInvoiceReport>(report);
            var invoiceNumberLabel = Assert.IsType<XRLabel>(invoiceReport.FindControl("InvoiceNumberLabel", true));
            Assert.Equal($"Invoice #: {invoiceNumber}", invoiceNumberLabel.Text);
            saleRepository.Verify(repository => repository.GetByInvoiceNoAsync(invoiceNumber, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_PurchaseOrderByOrderNumber_PopulatesPersistedLinesAndTotals()
        {
            const int purchaseId = 27;
            const string purchaseOrderNumber = "PUR-2026-000027";
            var purchase = new Purchase
            {
                Id = purchaseId,
                InvoiceNo = purchaseOrderNumber,
                SupplierId = 8,
                PurchaseDate = new DateTime(2026, 11, 28),
                TotalAmount = 100m,
                DiscountAmount = 5m,
                TaxAmount = 9.5m,
                NetAmount = 104.5m,
                PaidAmount = 40m,
                Notes = "Urgent restock"
            };

            var purchaseService = new Mock<IPurchaseService>();
            purchaseService.Setup(service => service.GetByIdAsync(purchaseId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);
            purchaseService.Setup(service => service.GetPurchaseDetailsAsync(purchaseId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[]
                {
                    new PurchaseDetail
                    {
                        PurchaseId = purchaseId,
                        ProductId = 7,
                        Quantity = 2,
                        UnitPrice = 50m,
                        DiscountAmount = 5m,
                        TaxAmount = 9.5m,
                        LineTotal = 104.5m
                    }
                });

            var productService = new Mock<IProductService>();
            productService.Setup(service => service.GetByIdAsync(7, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Product { Id = 7, Name = "Learning blocks" });
            var supplierService = new Mock<ISupplierService>();
            supplierService.Setup(service => service.GetByIdAsync(8, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Supplier { Id = 8, Name = "Bright Supplies" });
            var purchaseRepository = new Mock<IPurchaseRepository>();
            purchaseRepository.Setup(repository => repository.GetByInvoiceNoAsync(purchaseOrderNumber, It.IsAny<CancellationToken>()))
                .ReturnsAsync(purchase);

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IPurchaseService>(purchaseService.Object)
                .AddSingleton<IProductService>(productService.Object)
                .AddSingleton<ISupplierService>(supplierService.Object)
                .AddSingleton<ISettingService>(Mock.Of<ISettingService>())
                .AddSingleton<IPurchaseRepository>(purchaseRepository.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "PURCHASE_ORDER",
                new Dictionary<string, object> { ["EntityCode"] = purchaseOrderNumber });

            var purchaseReport = Assert.IsType<PurchaseInvoiceReport>(report);
            Assert.Equal("rptPurchaseOrder", purchaseReport.Name);
            Assert.Equal("Purchase Order", purchaseReport.DisplayName);
            Assert.Equal("PURCHASE ORDER", Assert.IsType<XRLabel>(purchaseReport.FindControl("PurchaseOrderTitleLabel", true)).Text);
            Assert.Equal($"PO #: {purchaseOrderNumber}", Assert.IsType<XRLabel>(purchaseReport.FindControl("PurchaseOrderNumberLabel", true)).Text);
            Assert.Contains("100.00", Assert.IsType<XRLabel>(purchaseReport.FindControl("SubtotalValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("104.50", Assert.IsType<XRLabel>(purchaseReport.FindControl("TotalValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("40.00", Assert.IsType<XRLabel>(purchaseReport.FindControl("AmountPaidValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("64.50", Assert.IsType<XRLabel>(purchaseReport.FindControl("BalanceDueValueLabel", true)).Text, StringComparison.Ordinal);
            var paymentTable = Assert.IsType<XRTable>(purchaseReport.FindControl("PurchasePaymentTable", true));
            Assert.Equal("Paid on current purchase record:", paymentTable.Rows[0].Cells[0].Text);
            Assert.Equal("Current purchase-record balance:", paymentTable.Rows[1].Cells[0].Text);
            Assert.Equal(
                "Note: Paid and balance values reflect the current purchase record and exclude later supplier payments.",
                Assert.IsType<XRLabel>(purchaseReport.FindControl("PurchaseOrderPaymentDisclosureLabel", true)).Text);

            var detailTable = Assert.IsType<XRTable>(purchaseReport.FindControl("PurchaseOrderDetailTable", true));
            Assert.Equal(2, detailTable.Rows.Count);
            Assert.Equal(7, detailTable.Rows[0].Cells.Count);
            Assert.Equal(7, detailTable.Rows[1].Cells.Count);
            Assert.Equal("Learning blocks", detailTable.Rows[1].Cells[1].Text);
            Assert.Equal("2", detailTable.Rows[1].Cells[2].Text);
            Assert.Contains("104.50", detailTable.Rows[1].Cells[6].Text, StringComparison.Ordinal);
            var detailBand = Assert.Single(purchaseReport.Bands.Cast<Band>().OfType<DetailBand>());
            var bandsContainingDetailTable = purchaseReport.Bands
                .Cast<Band>()
                .Where(band => band.Controls.Contains(detailTable))
                .ToArray();
            Assert.Same(detailBand, Assert.Single(bandsContainingDetailTable));
            Assert.Same(detailBand, detailTable.Parent);

            await purchaseReport.PopulateAsync(purchaseId);
            Assert.Equal(2, detailTable.Rows.Count);
            var populatedRows = detailTable.Rows.Cast<XRTableRow>().Skip(1).ToArray();
            Assert.Single(populatedRows);
            Assert.Equal("Learning blocks", populatedRows[0].Cells[1].Text);

            purchaseRepository.Verify(repository => repository.GetByInvoiceNoAsync(purchaseOrderNumber, It.IsAny<CancellationToken>()), Times.Once);
            purchaseService.Verify(service => service.GetPurchaseDetailsAsync(purchaseId, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_PurchaseReturn_UsesSavedHeaderAndLineAmounts()
        {
            const int returnId = 33;
            const string reportJson = """
                {
                  "ReportTitle": "ဝယ်ယူပြန်အပ်မှု အစီရင်ခံစာ",
                  "ReturnNo": "PR-2026-000033",
                  "ReturnDate": "2026-11-29T14:25:00",
                  "PurchaseId": 81,
                  "SupplierId": 24,
                  "TotalAmount": 41.13,
                  "Reason": "Damaged packaging",
                  "Notes": "Supplier pickup pending",
                  "Status": "PartiallyReceived",
                  "LineItems": [
                    {
                      "ProductId": 57,
                      "ProductName": "Learning tablet",
                      "Quantity": 4,
                      "ReceivedQuantity": 3,
                      "UnitPrice": 9.99,
                      "LineTotal": 36.42,
                      "Notes": "One carton still outstanding"
                    }
                  ]
                }
                """;
            var purchaseReportService = new Mock<IPurchaseReportService>();
            purchaseReportService
                .Setup(reportService => reportService.GeneratePurchaseReturnReportAsync(returnId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Encoding.UTF8.GetBytes(reportJson));

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IPurchaseReportService>(purchaseReportService.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "PURCHASE_RETURN",
                new Dictionary<string, object> { ["PurchaseReturnId"] = returnId });

            var purchaseReturnReport = Assert.IsType<PurchaseReturnReport>(report);
            Assert.Equal("rptPurchaseReturn", purchaseReturnReport.Name);
            Assert.Equal("PR-2026-000033", Assert.IsType<XRLabel>(purchaseReturnReport.FindControl("PurchaseReturnNoLabel", true)).Text.Replace("ပြန်အပ်မှုအမှတ်: ", "", StringComparison.Ordinal));
            Assert.Equal("K 41.13", Assert.IsType<XRLabel>(purchaseReturnReport.FindControl("PurchaseReturnTotalValueLabel", true)).Text);
            Assert.Contains("Damaged packaging", Assert.IsType<XRLabel>(purchaseReturnReport.FindControl("PurchaseReturnReasonLabel", true)).Text, StringComparison.Ordinal);

            var detailTable = Assert.IsType<XRTable>(purchaseReturnReport.FindControl("PurchaseReturnDetailTable", true));
            Assert.Equal(2, detailTable.Rows.Count);
            var detailRow = detailTable.Rows[1];
            Assert.Equal("Learning tablet", detailRow.Cells[1].Text);
            Assert.Equal("4", detailRow.Cells[2].Text);
            Assert.Equal("3", detailRow.Cells[3].Text);
            Assert.Contains("36.42", detailRow.Cells[5].Text, StringComparison.Ordinal);
            Assert.DoesNotContain("39.96", detailRow.Cells[5].Text, StringComparison.Ordinal);

            purchaseReportService.Verify(
                reportService => reportService.GeneratePurchaseReturnReportAsync(returnId, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_ProfitLoss_AggregatesTotalsAndLocationRevenueShares()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var reports = new[]
            {
                new StarProfitLossReport { Id = 1, LocationId = 1, FromDate = fromDate, ToDate = toDate, TotalRevenue = 100m, CostOfGoodsSold = 40m, OperatingExpenses = 10m },
                new StarProfitLossReport { Id = 2, LocationId = 2, FromDate = fromDate, ToDate = toDate, TotalRevenue = 300m, CostOfGoodsSold = 120m, OperatingExpenses = 30m }
            };
            var reportQuery = new Mock<IReportService>();
            reportQuery.Setup(query => query.GetProfitLossReportsAsync(0, fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(reports);
            var locations = new Mock<ILocationService>();
            locations.Setup(service => service.GetByIdAsync(1, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Location { Id = 1, Name = "Downtown" });
            locations.Setup(service => service.GetByIdAsync(2, It.IsAny<CancellationToken>()))
                .ReturnsAsync(new Location { Id = 2, Name = "Riverside" });

            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IReportService>(reportQuery.Object)
                .AddSingleton<ILocationService>(locations.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = fromDate,
                    ["DateTo"] = toDate,
                    ["LocationId"] = 0
                });

            var profitLossReport = Assert.IsType<ProfitLossReport>(report);
            Assert.Equal("rptProfitLoss", profitLossReport.Name);
            Assert.Contains("K 400.00", Assert.IsType<XRLabel>(report.FindControl("TotalRevenueValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("K 160.00", Assert.IsType<XRLabel>(report.FindControl("CostOfGoodsSoldValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("K 240.00", Assert.IsType<XRLabel>(report.FindControl("GrossProfitValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("60.00%", Assert.IsType<XRLabel>(report.FindControl("GrossMarginValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("K 40.00", Assert.IsType<XRLabel>(report.FindControl("OperatingExpensesValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("K 200.00", Assert.IsType<XRLabel>(report.FindControl("NetProfitValueLabel", true)).Text, StringComparison.Ordinal);
            Assert.Contains("50.00%", Assert.IsType<XRLabel>(report.FindControl("NetMarginValueLabel", true)).Text, StringComparison.Ordinal);

            var detailTable = Assert.IsType<XRTable>(report.FindControl("ProfitLossDetailTable", true));
            Assert.Equal(3, detailTable.Rows.Count);
            Assert.Equal("Downtown", detailTable.Rows[1].Cells[0].Text);
            Assert.Contains("25.00%", detailTable.Rows[1].Cells[2].Text, StringComparison.Ordinal);
            Assert.Equal("Riverside", detailTable.Rows[2].Cells[0].Text);
            Assert.Contains("75.00%", detailTable.Rows[2].Cells[2].Text, StringComparison.Ordinal);
            reportQuery.Verify(query => query.GetProfitLossReportsAsync(0, fromDate, toDate, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_ProfitLoss_EmptyRangeShowsZeroTotalsAndMessage()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var reportQuery = new Mock<IReportService>();
            reportQuery.Setup(query => query.GetProfitLossReportsAsync(0, fromDate, toDate, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Array.Empty<StarProfitLossReport>());
            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IReportService>(reportQuery.Object)
                .AddSingleton<ILocationService>(Mock.Of<ILocationService>())
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "PROFIT_LOSS",
                new Dictionary<string, object>
                {
                    ["DateFrom"] = fromDate,
                    ["DateTo"] = toDate,
                    ["LocationId"] = 0
                });

            Assert.Contains("K 0.00", Assert.IsType<XRLabel>(report.FindControl("TotalRevenueValueLabel", true)).Text, StringComparison.Ordinal);
            var detailTable = Assert.IsType<XRTable>(report.FindControl("ProfitLossDetailTable", true));
            Assert.Equal(2, detailTable.Rows.Count);
            Assert.Equal("No data for selected period", detailTable.Rows[1].Cells[0].Text);
        }

        [Fact]
        public async Task ProfitLossReport_ReusedAcrossPopulations_ReplacesPreviousDetailRows()
        {
            var fromDate = new DateTime(2026, 11, 1);
            var toDate = new DateTime(2026, 11, 30);
            var reportQuery = new Mock<IReportService>();
            reportQuery
                .SetupSequence(query => query.GetProfitLossReportsAsync(
                    It.IsAny<int>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<DateTime>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<StarProfitLossReport>)new[]
                {
                    new StarProfitLossReport { LocationId = 1, TotalRevenue = 100m },
                    new StarProfitLossReport { LocationId = 2, TotalRevenue = 300m }
                })
                .ReturnsAsync((IReadOnlyList<StarProfitLossReport>)Array.Empty<StarProfitLossReport>())
                .ReturnsAsync((IReadOnlyList<StarProfitLossReport>)new[]
                {
                    new StarProfitLossReport { LocationId = 3, TotalRevenue = 50m }
                });
            var locationService = new Mock<ILocationService>();
            locationService
                .Setup(service => service.GetByIdAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, CancellationToken _) => new Location { Id = id, Name = $"Location {id}" });
            using var report = new ProfitLossReport(reportQuery.Object, locationService.Object);
            var detailTable = Assert.IsType<XRTable>(report.FindControl("ProfitLossDetailTable", true));

            await report.PopulateAsync(0, fromDate, toDate);
            Assert.Equal(3, detailTable.Rows.Count);
            Assert.Equal("Location 1", detailTable.Rows[1].Cells[0].Text);

            await report.PopulateAsync(0, fromDate, toDate);
            Assert.Equal(2, detailTable.Rows.Count);
            Assert.Equal("No data for selected period", detailTable.Rows[1].Cells[0].Text);

            await report.PopulateAsync(0, fromDate, toDate);
            Assert.Equal(2, detailTable.Rows.Count);
            Assert.Equal("Location 3", detailTable.Rows[1].Cells[0].Text);
            Assert.Contains("K 50.00", Assert.IsType<XRLabel>(report.FindControl("TotalRevenueValueLabel", true)).Text, StringComparison.Ordinal);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_StarReorder_UsesSeededCodeAndSelectedParameters()
        {
            var asOfDate = new DateTime(2026, 11, 30, 16, 45, 0);
            var reportQuery = new Mock<IReportService>();
            reportQuery
                .Setup(query => query.GetReorderReportsAsync(7, asOfDate.Date, It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>)new[]
                {
                    new MMNextPOS.Domain.Models.StarReorderReport
                    {
                        LocationId = 7,
                        ProductId = 12,
                        ProductName = "Learning blocks",
                        CurrentStock = 2,
                        ReorderLevel = 5,
                        ReorderQuantity = 3,
                        SupplierName = "Bright Supplies",
                        DaysOfStock = 4
                    }
                });
            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IReportService>(reportQuery.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            using var report = await service.CreatePopulatedReportAsync(
                "StarReorder",
                new Dictionary<string, object>
                {
                    ["AsOfDate"] = asOfDate,
                    ["LocationId"] = 7
                });

            var reorderReport = Assert.IsType<StarReorderReportView>(report);
            Assert.Equal("rptStarReorder", reorderReport.Name);
            Assert.Equal("Reorder Level Report", reorderReport.DisplayName);
            var detailTable = Assert.IsType<XRTable>(reorderReport.FindControl("StarReorderDetailTable", true));
            var detailRow = Assert.Single(detailTable.Rows.Cast<XRTableRow>());
            Assert.Equal("Learning blocks", detailRow.Cells[0].Text);
            Assert.Equal("2", detailRow.Cells[1].Text);
            Assert.Equal("5", detailRow.Cells[2].Text);
            Assert.Equal("3", detailRow.Cells[3].Text);
            Assert.Equal("Bright Supplies", detailRow.Cells[4].Text);
            Assert.Equal("4", detailRow.Cells[5].Text);
            Assert.Equal("Filter date (current records only): 2026-11-30", Assert.IsType<XRLabel>(reorderReport.FindControl("ReorderReportDateLabel", true)).Text);
            Assert.Equal(
                "This filter date does not show historical stock. Historical stock levels cannot be reconstructed.",
                Assert.IsType<XRLabel>(reorderReport.FindControl("ReorderHistoricalSnapshotNoteLabel", true)).Text);
            reportQuery.Verify(
                query => query.GetReorderReportsAsync(7, asOfDate.Date, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task CreatePopulatedReportAsync_StarReorderWithoutLocation_DoesNotUseLocationZero()
        {
            var reportQuery = new Mock<IReportService>();
            using var serviceProvider = new ServiceCollection()
                .AddSingleton<IReportService>(reportQuery.Object)
                .BuildServiceProvider();
            var service = CreateService(serviceProvider);

            await Assert.ThrowsAsync<ArgumentException>(() => service.CreatePopulatedReportAsync(
                "StarReorder",
                new Dictionary<string, object> { ["AsOfDate"] = new DateTime(2026, 11, 30) }));

            reportQuery.Verify(
                query => query.GetReorderReportsAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task StarReorderReport_ReusedAcrossAsOfDates_ReplacesPreviousRows()
        {
            var asOfDate = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);
            var reportQuery = new Mock<IReportService>();
            reportQuery
                .SetupSequence(query => query.GetReorderReportsAsync(1, It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>)new[]
                {
                    new() { ProductName = "Blocks", CurrentStock = 2, ReorderLevel = 4 },
                    new() { ProductName = "Books", CurrentStock = 8, ReorderLevel = 4 }
                })
                .ReturnsAsync((IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>)new[]
                {
                    new() { ProductName = "Blocks", CurrentStock = 2, ReorderLevel = 4 }
                })
                .ReturnsAsync((IReadOnlyList<MMNextPOS.Domain.Models.StarReorderReport>)Array.Empty<MMNextPOS.Domain.Models.StarReorderReport>());
            using var report = new StarReorderReportView(reportQuery.Object);
            var detailTable = Assert.IsType<XRTable>(report.FindControl("StarReorderDetailTable", true));

            await report.PopulateAsync(1, asOfDate);
            Assert.Equal(2, detailTable.Rows.Count);
            Assert.Equal("Blocks", detailTable.Rows[0].Cells[0].Text);
            Assert.Equal("Books", detailTable.Rows[1].Cells[0].Text);
            Assert.Equal("Filter date (current records only): 2026-11-30", Assert.IsType<XRLabel>(report.FindControl("ReorderReportDateLabel", true)).Text);
            Assert.Equal("Total Products: 2", Assert.IsType<XRLabel>(report.FindControl("TotalProductsLabel", true)).Text);
            Assert.Equal("Products Needing Reorder: 1", Assert.IsType<XRLabel>(report.FindControl("ProductsNeedingReorderLabel", true)).Text);

            await report.PopulateAsync(1, asOfDate.AddDays(-1));
            Assert.Single(detailTable.Rows);
            Assert.Equal("Blocks", detailTable.Rows[0].Cells[0].Text);
            Assert.Equal("Total Products: 1", Assert.IsType<XRLabel>(report.FindControl("TotalProductsLabel", true)).Text);

            await report.PopulateAsync(1, asOfDate.AddDays(-3));
            Assert.Single(detailTable.Rows);
            Assert.Equal("No reorder data for selected date", detailTable.Rows[0].Cells[0].Text);
            Assert.Equal("Total Products: 0", Assert.IsType<XRLabel>(report.FindControl("TotalProductsLabel", true)).Text);
            Assert.Equal("Products Needing Reorder: 0", Assert.IsType<XRLabel>(report.FindControl("ProductsNeedingReorderLabel", true)).Text);
            reportQuery.Verify(
                query => query.GetReorderReportsAsync(1, asOfDate.Date, It.IsAny<CancellationToken>()),
                Times.Once);
            reportQuery.Verify(
                query => query.GetReorderReportsAsync(1, asOfDate.AddDays(-1).Date, It.IsAny<CancellationToken>()),
                Times.Once);
            reportQuery.Verify(
                query => query.GetReorderReportsAsync(1, asOfDate.AddDays(-3).Date, It.IsAny<CancellationToken>()),
                Times.Once);
        }

        [Fact]
        public async Task GetReportMenusAsync_ReportsOnly_ReturnsReportsInDisplayOrder()
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[]
                {
                    new ReportMenus { Code = "STOCK", Name = "Stock", IsReport = true, DisplayOrder = 2 },
                    new ReportMenus { Code = "HOME", Name = "Dashboard", IsReport = false, DisplayOrder = 1 },
                    new ReportMenus { Code = "SALES", Name = "Sales", IsReport = true, DisplayOrder = 1 }
                });

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Equal(new[] { "SALES", "STOCK" }, reports.Select(report => report.Code));
        }

        [Fact]
        public async Task GetReportMenusAsync_CashierSeesOnlyReportsWithCanViewGrant()
        {
            const int cashierRoleId = 17;
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[]
                {
                    new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true },
                    new ReportMenus { Code = "SALE_INVOICE", Name = "Sale Invoice", IsReport = true },
                    new ReportMenus { Code = "PROFIT_LOSS", Name = "Profit & Loss", IsReport = true }
                },
                new UserSession
                {
                    CurrentUser = new User { Id = 4, Username = "cashier" },
                    Roles = new[] { new Role { Id = cashierRoleId, Code = "Cashier" } }
                },
                new[]
                {
                    new MenuRole { RoleId = cashierRoleId, MenuCode = "SALE_HISTORY", CanView = true },
                    new MenuRole { RoleId = cashierRoleId, MenuCode = "SALE_INVOICE", CanView = false }
                });

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            var onlyReport = Assert.Single(reports);
            Assert.Equal("SALE_HISTORY", onlyReport.Code);
        }

        [Fact]
        public async Task ReportsNavigation_CustomRoleWithExplicitReportGrantIsAvailable()
        {
            const int roleId = 913;
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 44, Username = "report-viewer" },
                Roles = new[] { new Role { Id = roleId, Code = "CustomReportViewer" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[] { new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true } },
                userSession,
                new[] { new MenuRole { RoleId = roleId, MenuCode = "SALE_HISTORY", CanView = true } });

            var accessibleReports = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Equal("SALE_HISTORY", Assert.Single(accessibleReports).Code);
            Assert.True(MainForm.HasReportNavigationAccess(userSession, accessibleReports));
        }

        [Fact]
        public async Task ReportsNavigation_AwaitsMenuAuthorizationWithoutBlocking()
        {
            const int roleId = 915;
            var pendingMenus = new TaskCompletionSource<IReadOnlyList<ReportMenus>>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var reportMenuRepository = new Mock<IReportMenusRepository>();
            reportMenuRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .Returns(pendingMenus.Task);
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new MenuRole { RoleId = roleId, MenuCode = "SALE_HISTORY", CanView = true } });
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 46, Username = "async-report-viewer" },
                Roles = new[] { new Role { Id = roleId, Code = "CustomReportViewer" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                reportMenuRepository.Object,
                Mock.Of<IAuditService>(),
                serviceProvider,
                menuRoleService.Object,
                userSession);

            var accessTask = MainForm.HasReportNavigationAccessAsync(service, userSession);

            Assert.False(accessTask.IsCompleted);
            pendingMenus.SetResult(new[]
            {
                new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true }
            });
            Assert.True(await accessTask);
        }

        [Fact]
        public async Task ReportsNavigation_CloseDuringAsyncAuthorizationLoad_DoesNotUseLateSuccessfulResult()
        {
            const int roleId = 916;
            var pendingMenus = new TaskCompletionSource<IReadOnlyList<ReportMenus>>(
                TaskCreationOptions.RunContinuationsAsynchronously);
            var reportMenuRepository = new Mock<IReportMenusRepository>();
            reportMenuRepository
                .Setup(repository => repository.GetAllAsync(It.IsAny<CancellationToken>()))
                .Returns(pendingMenus.Task);
            var menuRoleService = new Mock<IMenuRoleService>();
            menuRoleService
                .Setup(service => service.GetAllAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(new[] { new MenuRole { RoleId = roleId, MenuCode = "SALE_HISTORY", CanView = true } });
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 47, Username = "closing-report-viewer" },
                Roles = new[] { new Role { Id = roleId, Code = "CustomReportViewer" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = new WinFormsReportService(
                reportMenuRepository.Object,
                Mock.Of<IAuditService>(),
                serviceProvider,
                menuRoleService.Object,
                userSession);
            using var cancellationSource = new CancellationTokenSource();

            var accessTask = MainForm.HasReportNavigationAccessAsync(
                service,
                userSession,
                cancellationSource.Token);

            Assert.False(accessTask.IsCompleted);
            cancellationSource.Cancel();
            pendingMenus.SetResult(new[]
            {
                new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true }
            });

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => accessTask);
            menuRoleService.Verify(
                roleService => roleService.GetAllAsync(It.IsAny<CancellationToken>()),
                Times.Never);
        }

        [Fact]
        public async Task ReportsNavigation_CustomRoleWithoutCanViewGrantIsUnavailable()
        {
            const int roleId = 914;
            var userSession = new UserSession
            {
                CurrentUser = new User { Id = 45, Username = "restricted-viewer" },
                Roles = new[] { new Role { Id = roleId, Code = "CustomRestrictedRole" } }
            };
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[] { new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true } },
                userSession,
                Array.Empty<MenuRole>());

            var accessibleReports = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Empty(accessibleReports);
            Assert.False(MainForm.HasReportNavigationAccess(userSession, accessibleReports));
        }

        [Theory]
        [InlineData("Admin", 11)]
        [InlineData("Manager", 12)]
        public async Task GetReportMenusAsync_AdminAndManagerRetainExplicitReportGrants(string roleCode, int roleId)
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[] { new ReportMenus { Code = "SALE_HISTORY", Name = "Sale History", IsReport = true } },
                new UserSession
                {
                    CurrentUser = new User { Id = roleId, Username = roleCode.ToLowerInvariant() },
                    Roles = new[] { new Role { Id = roleId, Code = roleCode } }
                },
                new[] { new MenuRole { RoleId = roleId, MenuCode = "SALE_HISTORY", CanView = true } });

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Equal("SALE_HISTORY", Assert.Single(reports).Code);
        }

        [Fact]
        public async Task GetReportMenusAsync_AddsBuiltInPurchaseReturnWhenMenuRowIsMissing()
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(serviceProvider);

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            var purchaseReturn = Assert.Single(reports);
            Assert.Equal("PURCHASE_RETURN", purchaseReturn.Code);
            Assert.Equal("ဝယ်ယူပြန်အပ်မှု", purchaseReturn.Name);
            Assert.True(purchaseReturn.IsReport);
        }

        [Fact]
        public async Task GetReportMenusAsync_DoesNotDuplicateExistingPurchaseReturnMenu()
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[]
                {
                    new ReportMenus { Code = "PURCHASE_RETURN", Name = "Purchase Return", IsReport = true, DisplayOrder = 15 }
                });

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            Assert.Single(reports);
            Assert.Equal("PURCHASE_RETURN", reports[0].Code);
        }

        [Theory]
        [InlineData("RPT_PURCHASE_RETURN")]
        [InlineData("PURCHASE_RETURN_INVOICE")]
        [InlineData("RPT_PURCHASE_RETURN_INVOICE")]
        public async Task GetReportMenusAsync_DoesNotDuplicatePurchaseReturnAliasMenu(string reportCode)
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(
                serviceProvider,
                new[]
                {
                    new ReportMenus { Code = reportCode, Name = "Purchase Return alias", IsReport = true, DisplayOrder = 15 }
                });

            var reports = await service.GetReportMenusAsync(includeReportsOnly: true);

            var purchaseReturn = Assert.Single(reports);
            Assert.Equal(reportCode, purchaseReturn.Code);
        }

        [Fact]
        public async Task GenerateReportAsync_CancelledRequest_ThrowsOperationCanceledException()
        {
            using var serviceProvider = new ServiceCollection().BuildServiceProvider();
            var service = CreateService(serviceProvider);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                service.GenerateReportAsync("DailySaleSummary", new Dictionary<string, object>(), cancellation.Token));
        }
    }
}
