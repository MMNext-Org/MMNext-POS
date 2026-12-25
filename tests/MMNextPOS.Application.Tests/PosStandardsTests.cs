using System;
using System.Collections.Generic;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class PosStandardsTests
    {
        [Fact]
        public void SplitPayment_CashAndQr_ChangeOnlyFromCash()
        {
            var svc = new SplitPaymentService();
            var r = svc.Evaluate(10000m, new[] { new Tender("KBZPay", 6000m), new Tender("Cash", 5000m) });
            Assert.True(r.IsValid);
            Assert.True(r.IsFullyPaid);
            Assert.Equal(1000m, r.ChangeAmount);
            Assert.Equal(10000m, r.AppliedTotal);
        }

        [Fact]
        public void SplitPayment_NonCashOverpay_IsRejected()
        {
            var svc = new SplitPaymentService();
            var r = svc.Evaluate(10000m, new[] { new Tender("Card", 12000m) });
            Assert.False(r.IsValid);
        }

        [Fact]
        public void SplitPayment_Shortfall_NeedsCreditPermission()
        {
            var svc = new SplitPaymentService();
            var tenders = new[] { new Tender("Cash", 4000m) };
            Assert.False(svc.Evaluate(10000m, tenders).IsFullyPaid);
            var credit = svc.Evaluate(10000m, tenders, allowCredit: true);
            Assert.True(credit.IsValid);
            Assert.Equal(6000m, credit.RemainingAmount);
        }

        [Fact]
        public void CashShift_ZReport_VarianceAndClose_XDoesNotClose()
        {
            var svc = new CashShiftService();
            var shift = new CashShift { OpeningFloat = 50000m, CashSales = 200000m, CashRefunds = 10000m, CashIn = 0m, CashOut = 30000m };
            var x = svc.BuildReport(shift, "X");
            Assert.Equal(210000m, x.ExpectedCash);
            Assert.Equal("Open", shift.Status);
            var counted = svc.DenominationTotal(new Dictionary<decimal, int> { [10000m] = 20, [5000m] = 1, [1000m] = 4 });
            Assert.Equal(209000m, counted);
            var z = svc.BuildReport(shift, "Z", counted);
            Assert.Equal(-1000m, z.Variance);
            Assert.Equal("Short", z.VarianceStatus);
            Assert.Equal("Closed", shift.Status);
            Assert.Throws<InvalidOperationException>(() => svc.BuildReport(shift, "Z", counted));
        }

        [Fact]
        public void CashMovement_MoneyOutNeedsReason()
        {
            var svc = new CashShiftService();
            Assert.NotEmpty(svc.ValidateMovement(new CashMovement { MovementType = "Payout", Amount = 5000m }));
            Assert.Empty(svc.ValidateMovement(new CashMovement { MovementType = "Payout", Amount = 5000m, Reason = "Supplier" }));
            Assert.NotEmpty(svc.ValidateMovement(new CashMovement { MovementType = "CashIn", Amount = 5000m }));
            Assert.Empty(svc.ValidateMovement(new CashMovement { MovementType = "CashIn", Amount = 5000m, Reason = "Float top-up" }));
        }

        [Fact]
        public void Stocktake_ShrinkageValuedAndApprovalFlagged()
        {
            var svc = new StocktakeService();
            var lines = new[]
            {
                new StocktakeLine { ProductId = 1, ExpectedQuantity = 100, CountedQuantity = 90, UnitCost = 10000m },
                new StocktakeLine { ProductId = 2, ExpectedQuantity = 50, CountedQuantity = 50, UnitCost = 1000m },
            };
            var s = svc.Summarize(lines);
            Assert.Equal(-100000m, s.TotalVarianceValue);
            Assert.Equal(100000m, s.ShrinkageValue);
            Assert.True(s.RequiresManagerApproval);
            Assert.Single(s.Adjustments);
            Assert.Equal(-10, s.Adjustments[0].Delta);
        }

        [Fact]
        public void Loyalty_EarnAndCappedRedeem()
        {
            var svc = new LoyaltyService();
            Assert.Equal(25, svc.EarnPoints(25500m));
            var r = svc.Redeem(balancePoints: 1000, requestedPoints: 1000, billTotal: 20000m);
            Assert.True(r.IsValid);
            Assert.Equal(400, r.PointsUsed); // 20% of 20,000 = 4,000 kyat = 400 points
            Assert.Equal(4000m, r.ValueAmount);
            Assert.False(svc.Redeem(50, 50, 20000m).IsValid);
        }

        [Fact]
        public void UnitConversion_DozenAndCustomBox()
        {
            var svc = new UnitConversionService();
            Assert.Equal(24m, svc.Convert(2m, "DOZEN", "PCS"));
            Assert.Equal(48m, svc.Convert(2m, "BOX", "PCS", new Dictionary<string, decimal> { ["BOX"] = 24m }));
            Assert.Equal(1000m, svc.PricePerUnit(12000m, "DOZEN", "PCS"));
            Assert.Throws<ArgumentException>(() => svc.Convert(1m, "SACK", "PCS"));
        }

        [Fact]
        public void Security_RoleMatrixAndManagerApproval()
        {
            var svc = new PosSecurityService();
            Assert.True(svc.HasPermission("Cashier", PosPermissions.SaleCreate));
            Assert.False(svc.HasPermission("Cashier", PosPermissions.SaleVoid));
            Assert.True(svc.HasPermission("Manager", PosPermissions.SaleVoid));
            Assert.False(svc.HasPermission("Manager", PosPermissions.BackupRestore));
            Assert.True(svc.RequiresManagerApproval("discount", discountPercent: 15m));
            Assert.False(svc.RequiresManagerApproval("discount", discountPercent: 5m));
            Assert.True(svc.RequiresManagerApproval("draweropen"));
        }

        [Fact]
        public void Security_PinHashVerifyAndLockout()
        {
            var svc = new PosSecurityService();
            var hash = svc.HashPin("1234");
            Assert.True(svc.VerifyPin("1234", hash));
            Assert.False(svc.VerifyPin("9999", hash));
            Assert.Throws<ArgumentException>(() => svc.HashPin("12"));
            var now = DateTime.UtcNow;
            Assert.True(svc.IsPinLockedOut(5, now.AddMinutes(-1), now));
            Assert.False(svc.IsPinLockedOut(5, now.AddMinutes(-10), now));
        }

        [Fact]
        public void CustomerDisplay_ShowsTotalTenderedChange()
        {
            var svc = new CustomerDisplayService();
            var lines = svc.FormatSale("Rice 1kg", 3500m, 10000m, 20000m, 10000m);
            Assert.Equal(4, lines.Count);
            Assert.Contains("TOTAL", lines[1]);
            Assert.All(lines, l => Assert.True(l.Length <= 20));
        }
    }
}
