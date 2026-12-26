using System;
using System.Collections.Generic;
using System.Linq;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class AnomalyDetectionServiceTests
    {
        private static readonly DateTime Day = new(2026, 12, 22, 10, 0, 0);

        private static AnomalySaleInput Sale(
            int id, int userId = 1, decimal subTotal = 10000m, decimal discount = 0m,
            string? status = "Completed", DateTime? date = null, string? invoiceNo = null)
            => new(id, invoiceNo ?? $"INV-{id}", userId, date ?? Day,
                   subTotal, discount, subTotal - discount, status);

        [Fact]
        public void NormalSalesAndReturns_ProduceNoFlags()
        {
            var sales = Enumerable.Range(1, 20).Select(i => Sale(i)).ToList();
            var returns = new[] { new AnomalyReturnInput(1, 1, 1, Day, 5000m) };

            var flags = new AnomalyDetectionService().Detect(sales, returns);

            Assert.Empty(flags);
        }

        [Fact]
        public void HighDiscountRate_IsFlagged()
        {
            var sales = new[] { Sale(1, discount: 5000m) }; // 50% of subtotal

            var flags = new AnomalyDetectionService().Detect(sales, Array.Empty<AnomalyReturnInput>());

            var flag = Assert.Single(flags);
            Assert.Equal("HighDiscountRate", flag.Rule);
            Assert.Equal(1, flag.SaleId);
        }

        [Fact]
        public void ReturnExceedingOriginalSale_IsHighSeverity()
        {
            var sales = new[] { Sale(1) };
            var returns = new[] { new AnomalyReturnInput(9, 1, 2, Day, 15000m) };

            var flags = new AnomalyDetectionService().Detect(sales, returns);

            var flag = Assert.Single(flags);
            Assert.Equal("ReturnExceedsSale", flag.Rule);
            Assert.Equal(AnomalySeverity.High, flag.Severity);
            Assert.Equal(9, flag.ReturnId);
        }

        [Fact]
        public void ExcessiveReturnsPerDay_IsFlagged()
        {
            var sales = Enumerable.Range(1, 30).Select(i => Sale(i, userId: 3)).ToList();
            var returns = Enumerable.Range(1, 6)
                .Select(i => new AnomalyReturnInput(i, i, 3, Day, 1000m))
                .ToList();

            var flags = new AnomalyDetectionService().Detect(sales, returns);

            Assert.Contains(flags, f => f.Rule == "ExcessiveReturns" && f.UserId == 3);
        }

        [Fact]
        public void CancelledSaleSpike_IsFlagged()
        {
            var sales = Enumerable.Range(1, 4)
                .Select(i => Sale(i, userId: 4, status: "Voided"))
                .ToList();

            var flags = new AnomalyDetectionService().Detect(sales, Array.Empty<AnomalyReturnInput>());

            var flag = Assert.Single(flags);
            Assert.Equal("CancelledSaleSpike", flag.Rule);
            Assert.Equal(4, flag.UserId);
        }

        [Fact]
        public void DuplicateInvoiceNo_AndAfterHours_AreFlagged()
        {
            var sales = new List<AnomalySaleInput>
            {
                Sale(1, invoiceNo: "INV-DUP"),
                Sale(2, invoiceNo: "INV-DUP"),
                Sale(3, date: new DateTime(2026, 12, 22, 2, 30, 0))
            };

            var flags = new AnomalyDetectionService().Detect(sales, Array.Empty<AnomalyReturnInput>());

            Assert.Contains(flags, f => f.Rule == "DuplicateInvoiceNo" && f.Severity == AnomalySeverity.High);
            Assert.Contains(flags, f => f.Rule == "AfterHoursSale" && f.Severity == AnomalySeverity.Low);
            // Highest severity first.
            Assert.Equal(AnomalySeverity.High, flags[0].Severity);
        }

        [Fact]
        public void CustomThresholds_AreRespected()
        {
            var sales = new[] { Sale(1, discount: 4000m) }; // 40%
            var options = new AnomalyOptions(MaxDiscountRate: 0.50m);

            var flags = new AnomalyDetectionService().Detect(sales, Array.Empty<AnomalyReturnInput>(), options);

            Assert.Empty(flags);
        }
    }
}
