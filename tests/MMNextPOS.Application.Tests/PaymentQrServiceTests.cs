using System;
using Microsoft.Extensions.Options;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class PaymentQrServiceTests
    {
        private static PaymentQrService CreateService(Func<DateTimeOffset>? clock = null)
        {
            var options = Options.Create(new PaymentQrOptions
            {
                KbzMerchantAccountId = "KBZ-MERCHANT-001",
                KbzMerchantName = "MMNext Store",
                WaveMerchantAccountId = "WAVE-MERCHANT-002",
                WaveMerchantName = "MMNext Store",
                MerchantCity = "Yangon",
                SessionExpiryMinutes = 15
            });
            return new PaymentQrService(options, clock);
        }

        [Fact]
        public void Crc16_MatchesKnownVector()
        {
            // CRC16-CCITT check value for "123456789".
            Assert.Equal(0x29B1, PaymentQrService.ComputeCrc16("123456789"));
        }

        [Theory]
        [InlineData(PaymentQrProvider.KbzPay, "KBZ-MERCHANT-001")]
        [InlineData(PaymentQrProvider.WavePay, "WAVE-MERCHANT-002")]
        public void BuildPayload_EmbedsAmountInvoiceRefAndMerchant(
            PaymentQrProvider provider, string merchantAccountId)
        {
            var result = CreateService().BuildPayload(provider, 15000m, "INV-2026-0001");

            var fields = PaymentQrService.ParsePayload(result.Payload);
            Assert.Equal("01", fields["00"]);
            Assert.Equal("12", fields["01"]); // dynamic: amount embedded
            Assert.Contains(merchantAccountId, fields["26"]);
            Assert.Equal("104", fields["53"]); // MMK
            Assert.Equal("15000.00", fields["54"]);
            Assert.Equal("MM", fields["58"]);
            Assert.Equal("MMNext Store", fields["59"]);
            Assert.Contains("INV-2026-0001", fields["62"]);
            Assert.Equal(15000m, result.Amount);
        }

        [Fact]
        public void BuildPayload_RejectsTamperedPayloadOnParse()
        {
            var result = CreateService().BuildPayload(
                PaymentQrProvider.KbzPay, 5000m, "INV-1");
            var tampered = result.Payload.Replace("5000.00", "9000.00");

            Assert.Throws<FormatException>(() => PaymentQrService.ParsePayload(tampered));
        }

        [Fact]
        public void BuildPayload_UnconfiguredMerchant_ThrowsInsteadOfUnscannableQr()
        {
            var service = new PaymentQrService(Options.Create(new PaymentQrOptions()));

            Assert.False(service.IsConfigured(PaymentQrProvider.KbzPay));
            Assert.Throws<InvalidOperationException>(
                () => service.BuildPayload(PaymentQrProvider.KbzPay, 1000m, "INV-1"));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(-100)]
        public void BuildPayload_NonPositiveAmount_Throws(decimal amount)
        {
            Assert.Throws<ArgumentOutOfRangeException>(
                () => CreateService().BuildPayload(PaymentQrProvider.WavePay, amount, "INV-1"));
        }

        [Fact]
        public void Session_ManualConfirm_RecordsCashierAndProviderRef()
        {
            var now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
            var session = CreateService(() => now)
                .CreateSession(PaymentQrProvider.KbzPay, 25000m, "INV-9");

            session.Confirm("cashier-aung", "KBZTXN123", now.AddMinutes(2));

            Assert.Equal(PaymentQrSessionStatus.Confirmed, session.Status);
            Assert.Equal("cashier-aung", session.ConfirmedBy);
            Assert.Equal("KBZTXN123", session.ProviderTransactionRef);
            // Double-confirm must be impossible.
            Assert.Throws<InvalidOperationException>(
                () => session.Confirm("cashier-aung", null, now.AddMinutes(3)));
        }

        [Fact]
        public void Session_ConfirmAfterExpiry_MarksExpiredAndThrows()
        {
            var now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
            var session = CreateService(() => now)
                .CreateSession(PaymentQrProvider.WavePay, 25000m, "INV-10");

            Assert.True(session.IsExpiredAt(now.AddMinutes(16)));
            Assert.Throws<InvalidOperationException>(
                () => session.Confirm("cashier-aung", null, now.AddMinutes(16)));
            Assert.Equal(PaymentQrSessionStatus.Expired, session.Status);
        }

        [Fact]
        public void Session_Cancel_IsTerminal()
        {
            var now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
            var session = CreateService(() => now)
                .CreateSession(PaymentQrProvider.KbzPay, 1000m, "INV-11");

            session.Cancel(now.AddMinutes(1));

            Assert.Equal(PaymentQrSessionStatus.Cancelled, session.Status);
            Assert.Throws<InvalidOperationException>(
                () => session.Confirm("cashier-aung", null, now.AddMinutes(2)));
        }
    }
}
