using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using MMNextPOS.Infrastructure;
using MMNextPOS.Infrastructure.Repositories;
using Moq;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    /// <summary>
    /// POS-standards UI wiring logic: split tender persistence, loyalty
    /// earn/redeem at checkout, credit limit, cash-shift drawer totals,
    /// PIN login, manager approval, payment breakdown, terminal id.
    /// </summary>
    public class PosStandardsUiTests
    {
        // ---------- payment breakdown / terminal ----------

        [Fact]
        public void Breakdown_GroupsByMethod_WithShare_ExcludesCancelled()
        {
            var svc = new PaymentBreakdownService();
            var rows = svc.ByMethod(new[]
            {
                new Payment { Method = "Cash", Amount = 4000m, SaleId = 1, Status = "Completed" },
                new Payment { Method = "KBZPay", Amount = 6000m, SaleId = 1, Status = "Completed" },
                new Payment { Method = "Cash", Amount = 2000m, SaleId = 2, Status = "Completed" },
                new Payment { Method = "Card", Amount = 9999m, SaleId = 3, Status = "Cancelled" },
            });
            Assert.Equal(2, rows.Count);
            var cash = rows.Single(r => r.Method == "Cash");
            Assert.Equal(6000m, cash.TotalAmount);
            Assert.Equal(2, cash.SaleCount);
            Assert.Equal(50.0m, cash.SharePercent);
            Assert.Equal(6000m, rows.Single(r => r.Method == "KBZPay").TotalAmount);
        }

        [Fact]
        public void Breakdown_ByTerminal_ExcludesVoided_GroupsLegacy()
        {
            var svc = new PaymentBreakdownService();
            var rows = svc.ByTerminal(new[]
            {
                new Sale { TerminalId = "TILL1-ABCD1234", NetAmount = 10000m, PaidAmount = 10000m, Status = "Completed" },
                new Sale { TerminalId = "TILL1-ABCD1234", NetAmount = 5000m, PaidAmount = 3000m, Status = "Completed" },
                new Sale { TerminalId = "TILL1-ABCD1234", NetAmount = 7000m, PaidAmount = 7000m, Status = "Voided" },
                new Sale { TerminalId = null, NetAmount = 1000m, PaidAmount = 1000m, Status = "Completed" },
            });
            var till = rows.Single(r => r.TerminalId == "TILL1-ABCD1234");
            Assert.Equal(2, till.SaleCount);
            Assert.Equal(15000m, till.SalesTotal);
            Assert.Equal(13000m, till.PaidTotal);
            Assert.Contains(rows, r => r.TerminalId == "(no terminal)");
        }

        [Fact]
        public void TerminalId_SanitizesAndCaps()
        {
            Assert.Equal("LEO-PC-ABCDEF12", TerminalIdFactory.FromMachine("LEO PC", "abcdef1234567890"));
            Assert.Equal("TILL", TerminalIdFactory.FromMachine("  ", null));
            Assert.True(TerminalIdFactory.FromMachine(new string('A', 100), "hash").Length <= 64);
        }

        // ---------- PIN login / manager approval ----------

        private static (PosAuthService Service, Mock<IUserRepository> Users) CreateAuthService(
            User user, params string[] roleCodes)
        {
            var users = new Mock<IUserRepository>();
            users.Setup(r => r.GetByUsernameAcrossTenantsAsync(user.Username, It.IsAny<CancellationToken>()))
                 .ReturnsAsync(user);
            users.Setup(r => r.GetByIdAsync(user.Id, It.IsAny<CancellationToken>())).ReturnsAsync(user);
            users.Setup(r => r.UpdateAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()))
                 .Returns(Task.CompletedTask);
            var userRoles = new Mock<IUserRoleRepository>();
            userRoles.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                     .ReturnsAsync(roleCodes.Select((_, i) => new UserRole { UserId = user.Id, RoleId = i + 1 }).ToList());
            var roles = new Mock<IRoleRepository>();
            roles.Setup(r => r.GetAllAsync(It.IsAny<CancellationToken>()))
                 .ReturnsAsync(roleCodes.Select((code, i) => new Role { Id = i + 1, Code = code, Name = code, IsActive = true }).ToList());
            return (new PosAuthService(users.Object, userRoles.Object, roles.Object, new PosSecurityService()), users);
        }

        [Fact]
        public async Task PinLogin_CorrectPin_Succeeds_WrongPin_Fails()
        {
            var security = new PosSecurityService();
            var cashier = new User
            {
                Id = 5,
                Username = "cashier1",
                FullName = "Cashier One",
                IsActive = true,
                PinHash = security.HashPin("1234"),
                PasswordHash = UserService.HashPassword("secret1")
            };
            var (svc, _) = CreateAuthService(cashier, "Cashier");
            Assert.NotNull(await svc.AuthenticateByPinAsync("cashier1", "1234"));
            Assert.Null(await svc.AuthenticateByPinAsync("cashier1", "9999"));
        }

        [Fact]
        public async Task ManagerApproval_CashierCannotApprove_ManagerPinCan()
        {
            var security = new PosSecurityService();
            var cashier = new User
            {
                Id = 5,
                Username = "cashier1",
                IsActive = true,
                PinHash = security.HashPin("1234"),
                PasswordHash = UserService.HashPassword("secret1")
            };
            var (cashierSvc, _) = CreateAuthService(cashier, "Cashier");
            var denied = await cashierSvc.VerifyManagerApprovalAsync(
                "cashier1", "1234", secretIsPin: true, PosPermissions.SaleVoid);
            Assert.False(denied.Approved);

            var manager = new User
            {
                Id = 2,
                Username = "manager1",
                IsActive = true,
                PinHash = security.HashPin("4321"),
                PasswordHash = UserService.HashPassword("managerpw")
            };
            var (managerSvc, _) = CreateAuthService(manager, "Manager");
            var approved = await managerSvc.VerifyManagerApprovalAsync(
                "manager1", "4321", secretIsPin: true, PosPermissions.SaleVoid);
            Assert.True(approved.Approved);
            Assert.Equal(2, approved.Approver!.Id);

            var wrongPw = await managerSvc.VerifyManagerApprovalAsync(
                "manager1", "nope", secretIsPin: false, PosPermissions.SaleRefund);
            Assert.False(wrongPw.Approved);
        }

        [Fact]
        public void RolesHavePermission_CashierDiscountApplyButNotOverride()
        {
            var (svc, _) = CreateAuthService(new User { Username = "x" }, "Cashier");
            Assert.True(svc.RolesHavePermission(new[] { "Cashier" }, PosPermissions.DiscountApply));
            Assert.False(svc.RolesHavePermission(new[] { "Cashier" }, PosPermissions.DiscountOverride));
            Assert.True(svc.RolesHavePermission(new[] { "Cashier", "Manager" }, PosPermissions.DiscountOverride));
        }

        // ---------- checkout wiring (split / loyalty / shift / credit) ----------

        private sealed class CheckoutHarness
        {
            public Mock<IPaymentService> Payments = new();
            public Mock<ICustomerRepository> Customers = new();
            public Mock<ILoyaltyTransactionRepository> LoyaltyLedger = new();
            public Mock<ICashShiftRepository> Shifts = new();
            public Mock<IOutstandingService> Outstanding = new();
            public List<Payment> SavedPayments = new();
            public List<LoyaltyTransaction> SavedLedger = new();
            public Customer Customer = new() { Id = 1, Code = "C1", Name = "Aye Aye", IsActive = true };
            public CashShift Shift = new() { Id = 9, UserId = 5, Status = "Open", OpeningFloat = 50000m };

            public ISalesService CreateService()
            {
                var productRepo = new Mock<IProductRepository>();
                productRepo.Setup(r => r.TryDecrementStockAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync(true);
                var saleRepo = new Mock<ISaleRepository>();
                saleRepo.Setup(r => r.CreateSaleWithDetailsAsync(It.IsAny<Sale>(), It.IsAny<IEnumerable<SaleDetail>>(), It.IsAny<CancellationToken>()))
                        .Callback((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s.Id = 42)
                        .ReturnsAsync((Sale s, IEnumerable<SaleDetail> d, CancellationToken ct) => s);
                var stockMovement = new Mock<IStockMovementService>();
                stockMovement.Setup(s => s.AddSaleMovementAsync(It.IsAny<Sale>(), It.IsAny<IReadOnlyList<SaleDetail>>(), It.IsAny<int?>(), It.IsAny<CancellationToken>()))
                             .ReturnsAsync(new StockMovement { Id = 100 });
                var invoiceNumbers = new Mock<IInvoiceNumberGenerator>();
                invoiceNumbers.Setup(n => n.NextAsync("INV", It.IsAny<CancellationToken>())).ReturnsAsync("INV-2026-000042");
                var invoices = new Mock<IInvoiceService>();
                invoices.Setup(i => i.AddAsync(It.IsAny<Invoice>(), It.IsAny<CancellationToken>()))
                        .ReturnsAsync((Invoice inv, CancellationToken ct) => inv);
                Outstanding.Setup(o => o.AddCustomerOutstandingAsync(It.IsAny<CustomerOutstanding>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync((CustomerOutstanding co, CancellationToken ct) => co);
                Outstanding.Setup(o => o.GetCustomerOutstandingAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                           .ReturnsAsync(new List<CustomerOutstanding>());
                Payments.Setup(p => p.AddAsync(It.IsAny<Payment>(), It.IsAny<CancellationToken>()))
                        .Callback((Payment p, CancellationToken ct) => SavedPayments.Add(p))
                        .ReturnsAsync((Payment p, CancellationToken ct) => p);
                Customers.Setup(c => c.GetByIdAsync(1, It.IsAny<CancellationToken>())).ReturnsAsync(Customer);
                Customers.Setup(c => c.UpdateAsync(It.IsAny<Customer>(), It.IsAny<CancellationToken>()))
                         .Returns(Task.CompletedTask);
                LoyaltyLedger.Setup(l => l.AddAsync(It.IsAny<LoyaltyTransaction>(), It.IsAny<CancellationToken>()))
                             .Callback((LoyaltyTransaction t, CancellationToken ct) => SavedLedger.Add(t))
                             .ReturnsAsync((LoyaltyTransaction t, CancellationToken ct) => t);
                Shifts.Setup(s => s.GetByIdAsync(9, It.IsAny<CancellationToken>())).ReturnsAsync(Shift);
                Shifts.Setup(s => s.UpdateAsync(It.IsAny<CashShift>(), It.IsAny<CancellationToken>()))
                      .Returns(Task.CompletedTask);
                var tax = new Mock<ITaxRateService>();
                tax.Setup(t => t.GetTaxRateForCustomerAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(0m);

                return new SalesService(
                    saleRepo.Object, new Mock<ISaleDetailRepository>().Object, productRepo.Object,
                    new Mock<IUnitOfWork>().Object, new Mock<IAuditService>().Object,
                    stockMovement.Object, invoiceNumbers.Object, invoices.Object, Outstanding.Object,
                    new Mock<ISalesReturnRepository>().Object, new Mock<ISalesReturnDetailRepository>().Object,
                    new Mock<IReturnNumberGenerator>().Object, Payments.Object, tax.Object,
                    new Mock<ISalePrintService>().Object,
                    splitPaymentService: new SplitPaymentService(),
                    loyaltyService: new LoyaltyService(),
                    loyaltyRepo: LoyaltyLedger.Object,
                    customerRepo: Customers.Object,
                    cashShiftRepo: Shifts.Object);
            }
        }

        [Fact]
        public async Task SplitTender_PersistsRowPerTender_ChangeFromCash_ShiftAndLoyalty()
        {
            var h = new CheckoutHarness();
            var svc = h.CreateService();
            var sale = new Sale { CustomerId = 1, TerminalId = "TILL1-ABCD1234", CashShiftId = 9 };
            var details = new[] { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5000m } };
            var payment = new SalePaymentRequest
            {
                Tenders = new[] { new Tender("KBZPay", 6000m, "REF1"), new Tender("Cash", 5000m) }
            };

            var result = await svc.CreateSaleAsync(sale, details, payment);

            Assert.Equal("Split", result.PaymentMethod);
            Assert.Equal(10000m, result.PaidAmount);
            Assert.Equal(1000m, result.ChangeAmount);
            Assert.Equal(2, h.SavedPayments.Count);
            Assert.Equal(6000m, h.SavedPayments.Single(p => p.Method == "KBZPay").Amount);
            Assert.Equal(4000m, h.SavedPayments.Single(p => p.Method == "Cash").Amount);
            Assert.Equal(4000m, h.Shift.CashSales);
            Assert.Equal(10, result.LoyaltyPointsEarned);
            Assert.Equal(10, h.Customer.LoyaltyPoints);
            Assert.Single(h.SavedLedger);
            Assert.Equal("Earn", h.SavedLedger[0].TransactionType);
        }

        [Fact]
        public async Task LoyaltyRedeem_DiscountsBill_AndLedgerBalances()
        {
            var h = new CheckoutHarness();
            h.Customer.LoyaltyPoints = 500;
            var svc = h.CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new[] { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5000m } };
            var payment = new SalePaymentRequest
            {
                AmountTendered = 8000m,
                Method = "Cash",
                LoyaltyPointsToRedeem = 200
            };

            var result = await svc.CreateSaleAsync(sale, details, payment);

            Assert.Equal(8000m, result.NetAmount);
            Assert.Equal(2000m, result.DiscountAmount);
            Assert.Equal(200, result.LoyaltyPointsRedeemed);
            Assert.Equal(8, result.LoyaltyPointsEarned);
            Assert.Equal(308, h.Customer.LoyaltyPoints);
            Assert.Equal(2, h.SavedLedger.Count);
            Assert.Equal(-200, h.SavedLedger[0].Points);
            Assert.Equal(300, h.SavedLedger[0].BalanceAfter);
            Assert.Equal(308, h.SavedLedger[1].BalanceAfter);
        }

        [Fact]
        public async Task CreditLimit_UnpaidOverLimit_IsRejected()
        {
            var h = new CheckoutHarness();
            h.Customer.CreditLimit = 5000m;
            var svc = h.CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new[] { new SaleDetail { ProductId = 1, Quantity = 2, UnitPrice = 5000m } };
            var payment = new SalePaymentRequest { AmountTendered = 1000m, Method = "Cash" };

            await Assert.ThrowsAsync<ValidationException>(
                () => svc.CreateSaleAsync(sale, details, payment));
        }

        [Fact]
        public async Task SplitTender_NonCashOverpay_IsRejected()
        {
            var h = new CheckoutHarness();
            var svc = h.CreateService();
            var sale = new Sale { CustomerId = 1 };
            var details = new[] { new SaleDetail { ProductId = 1, Quantity = 1, UnitPrice = 5000m } };
            var payment = new SalePaymentRequest { Tenders = new[] { new Tender("Card", 6000m) } };

            await Assert.ThrowsAsync<ValidationException>(
                () => svc.CreateSaleAsync(sale, details, payment));
        }
    }
}
