using System;
using System.Text;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class EReceiptShareServiceTests
    {
        private static EReceiptData SampleReceipt()
        {
            var data = new EReceiptData
            {
                ShopName = "MMNext ဆိုင်",
                ShopPhone = "09 123 456 789",
                InvoiceRef = "INV-2026-0001",
                SaleDate = new DateTimeOffset(2026, 12, 23, 10, 30, 0, TimeSpan.FromHours(6.5)),
                CustomerName = "ဒေါ်မေမေ",
                SubTotal = 17000m,
                DiscountAmount = 1000m,
                TaxAmount = 0m,
                TotalAmount = 16000m,
                PaidAmount = 20000m,
                ChangeAmount = 4000m,
                PaymentMethod = "KBZPay QR"
            };
            data.Lines.Add(new EReceiptLine("ဆန် 1kg", 2m, 3500m));
            data.Lines.Add(new EReceiptLine("Cooking Oil", 1m, 10000m));
            return data;
        }

        [Fact]
        public void BuildReceiptText_ShowsLinesTotalsAndMyanmarIntact()
        {
            var text = new EReceiptShareService().BuildReceiptText(SampleReceipt());

            Assert.Contains("MMNext ဆိုင်", text);
            Assert.Contains("INV-2026-0001", text);
            Assert.Contains("ဆန် 1kg", text);
            Assert.Contains("7,000", text);
            Assert.Contains("TOTAL", text);
            Assert.Contains("16,000 Ks", text);
            Assert.Contains("4,000", text); // change
            Assert.Contains("KBZPay QR", text);
            Assert.Contains("ကျေးဇူးတင်ပါတယ်", text);
        }

        [Fact]
        public void BuildShareLinks_UrlEncodesReceiptText()
        {
            var service = new EReceiptShareService();
            var links = service.BuildShareLinks(SampleReceipt(), "09 987 654 321");

            Assert.StartsWith("https://t.me/share/url?url=&text=", links.TelegramShareUrl);
            Assert.StartsWith("viber://forward?text=", links.ViberShareUrl);
            Assert.DoesNotContain("\n", links.TelegramShareUrl);
            Assert.DoesNotContain(" ", links.ViberShareUrl);

            var encoded = links.TelegramShareUrl.Substring(
                "https://t.me/share/url?url=&text=".Length);
            Assert.Equal(
                service.BuildReceiptText(SampleReceipt()),
                Uri.UnescapeDataString(encoded));

            Assert.Equal("https://t.me/+959987654321", links.TelegramChatUrl);
            Assert.Equal(
                "viber://chat?number=" + Uri.EscapeDataString("+959987654321"),
                links.ViberChatUrl);
        }

        [Theory]
        [InlineData("09 123 456 789", "+959123456789")]
        [InlineData("+95 9 123 456 789", "+959123456789")]
        [InlineData("959123456789", "+959123456789")]
        [InlineData("01 234 567", null)] // landline: no chat deep link
        [InlineData("", null)]
        [InlineData(null, null)]
        public void NormalizeMyanmarPhone_HandlesCommonForms(string? input, string? expected)
        {
            Assert.Equal(expected, EReceiptShareService.NormalizeMyanmarPhone(input));
        }

        [Fact]
        public void BuildShareLinks_WithoutPhone_HasNoChatLinks()
        {
            var links = new EReceiptShareService().BuildShareLinks(SampleReceipt());

            Assert.Null(links.TelegramChatUrl);
            Assert.Null(links.ViberChatUrl);
        }

        [Fact]
        public void BuildReceiptPdf_ProducesValidLookingPdfWithToUnicode()
        {
            var pdf = new EReceiptShareService().BuildReceiptPdf(SampleReceipt());
            var text = Encoding.ASCII.GetString(pdf);

            Assert.StartsWith("%PDF-1.4", text);
            Assert.Contains("/ToUnicode", text);
            Assert.Contains("beginbfchar", text);
            Assert.Contains("startxref", text);
            Assert.EndsWith("%%EOF\n", text);

            // startxref must point at the xref table.
            var marker = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
            var offset = int.Parse(text.Substring(marker + "startxref\n".Length)
                .Split('\n')[0]);
            Assert.Equal("xref", text.Substring(offset, 4));
        }
    }
}
