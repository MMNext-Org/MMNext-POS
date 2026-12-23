using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MMNextPOS.Application.Services
{
    public sealed class EReceiptLine
    {
        public EReceiptLine(string name, decimal quantity, decimal unitPrice)
        {
            Name = name ?? throw new ArgumentNullException(nameof(name));
            Quantity = quantity;
            UnitPrice = unitPrice;
        }

        public string Name { get; }
        public decimal Quantity { get; }
        public decimal UnitPrice { get; }
        public decimal LineTotal => Quantity * UnitPrice;
    }

    /// <summary>
    /// Everything an e-receipt shows. Built by the caller from a completed
    /// sale; nothing here is sent anywhere by this service — the cashier
    /// opens the deep link and presses send in Viber/Telegram themselves,
    /// so no customer data leaves the device except what the cashier sends.
    /// </summary>
    public sealed class EReceiptData
    {
        public string ShopName { get; set; } = "";
        public string? ShopPhone { get; set; }
        public string InvoiceRef { get; set; } = "";
        public DateTimeOffset SaleDate { get; set; }
        public string? CustomerName { get; set; }
        public List<EReceiptLine> Lines { get; } = new List<EReceiptLine>();
        public decimal SubTotal { get; set; }
        public decimal DiscountAmount { get; set; }
        public decimal TaxAmount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
        public decimal ChangeAmount { get; set; }
        public string? PaymentMethod { get; set; }
        public string CurrencyLabel { get; set; } = "Ks";
    }

    public sealed class EReceiptShareLinks
    {
        public EReceiptShareLinks(string telegramShareUrl, string viberShareUrl,
            string? telegramChatUrl, string? viberChatUrl)
        {
            TelegramShareUrl = telegramShareUrl;
            ViberShareUrl = viberShareUrl;
            TelegramChatUrl = telegramChatUrl;
            ViberChatUrl = viberChatUrl;
        }

        /// <summary>Opens Telegram's share picker with the receipt text prefilled.</summary>
        public string TelegramShareUrl { get; }

        /// <summary>Opens Viber's forward picker with the receipt text prefilled.</summary>
        public string ViberShareUrl { get; }

        /// <summary>
        /// Opens the customer's Telegram chat when a phone number is known.
        /// Telegram cannot prefill a message to a specific user via deep
        /// link, so the cashier pastes the receipt text there.
        /// </summary>
        public string? TelegramChatUrl { get; }

        /// <summary>Opens the customer's Viber chat when a phone number is known.</summary>
        public string? ViberChatUrl { get; }
    }

    public interface IEReceiptShareService
    {
        string BuildReceiptText(EReceiptData data);
        EReceiptShareLinks BuildShareLinks(EReceiptData data, string? customerPhone = null);

        /// <summary>
        /// Minimal single-page PDF of the receipt text. Myanmar text is
        /// carried as UTF-16BE with a ToUnicode map so it copies/searches
        /// correctly; glyph rendering depends on the viewer's font fallback
        /// because no Myanmar font is embedded. The text share links are
        /// the primary path (Myanmar renders natively in both apps).
        /// </summary>
        byte[] BuildReceiptPdf(EReceiptData data);
    }

    public sealed class EReceiptShareService : IEReceiptShareService
    {
        private const int ReceiptWidth = 36;

        public string BuildReceiptText(EReceiptData data)
        {
            Validate(data);
            var builder = new StringBuilder();
            builder.AppendLine(Center(data.ShopName.Trim()));
            if (!string.IsNullOrWhiteSpace(data.ShopPhone))
            {
                builder.AppendLine(Center(data.ShopPhone.Trim()));
            }

            builder.AppendLine(new string('-', ReceiptWidth));
            builder.AppendLine($"Invoice: {data.InvoiceRef}");
            builder.AppendLine("Date: " + data.SaleDate.ToString(
                "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(data.CustomerName))
            {
                builder.AppendLine($"Customer: {data.CustomerName.Trim()}");
            }

            builder.AppendLine(new string('-', ReceiptWidth));
            foreach (var line in data.Lines)
            {
                builder.AppendLine(line.Name);
                builder.AppendLine(Row(
                    $"  {FormatQuantity(line.Quantity)} x {FormatMoney(line.UnitPrice)}",
                    FormatMoney(line.LineTotal)));
            }

            builder.AppendLine(new string('-', ReceiptWidth));
            builder.AppendLine(Row("Subtotal", FormatMoney(data.SubTotal)));
            if (data.DiscountAmount != 0)
            {
                builder.AppendLine(Row("Discount", "-" + FormatMoney(data.DiscountAmount)));
            }

            if (data.TaxAmount != 0)
            {
                builder.AppendLine(Row("Tax", FormatMoney(data.TaxAmount)));
            }

            builder.AppendLine(Row("TOTAL", FormatMoney(data.TotalAmount) + " " + data.CurrencyLabel));
            if (data.PaidAmount != 0)
            {
                builder.AppendLine(Row("Paid", FormatMoney(data.PaidAmount)));
            }

            if (data.ChangeAmount != 0)
            {
                builder.AppendLine(Row("Change", FormatMoney(data.ChangeAmount)));
            }

            if (!string.IsNullOrWhiteSpace(data.PaymentMethod))
            {
                builder.AppendLine($"Payment: {data.PaymentMethod.Trim()}");
            }

            builder.AppendLine(new string('-', ReceiptWidth));
            builder.AppendLine(Center("Thank you! ကျေးဇူးတင်ပါတယ်"));
            return builder.ToString().TrimEnd('\r', '\n');
        }

        public EReceiptShareLinks BuildShareLinks(EReceiptData data, string? customerPhone = null)
        {
            var text = Uri.EscapeDataString(BuildReceiptText(data));
            var telegramShare = "https://t.me/share/url?url=&text=" + text;
            var viberShare = "viber://forward?text=" + text;

            string? telegramChat = null;
            string? viberChat = null;
            var normalized = NormalizeMyanmarPhone(customerPhone);
            if (normalized != null)
            {
                telegramChat = "https://t.me/" + normalized;
                viberChat = "viber://chat?number=" + Uri.EscapeDataString(normalized);
            }

            return new EReceiptShareLinks(telegramShare, viberShare, telegramChat, viberChat);
        }

        /// <summary>
        /// Normalizes a Myanmar mobile number to +95 form ("09..." and
        /// "959..." both become "+959..."). Returns null for anything that
        /// does not look like a Myanmar mobile number, so no broken deep
        /// link is produced.
        /// </summary>
        public static string? NormalizeMyanmarPhone(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone))
            {
                return null;
            }

            var digits = new StringBuilder();
            foreach (var c in phone.Trim())
            {
                if (char.IsDigit(c))
                {
                    digits.Append(c);
                }
            }

            var value = digits.ToString();
            if (value.StartsWith("959", StringComparison.Ordinal))
            {
                value = "+" + value;
            }
            else if (value.StartsWith("09", StringComparison.Ordinal))
            {
                value = "+95" + value.Substring(1);
            }
            else
            {
                return null;
            }

            // +95 9 xxx xxx xxx — 11 to 13 characters including '+'.
            return value.Length >= 11 && value.Length <= 13 ? value : null;
        }

        public byte[] BuildReceiptPdf(EReceiptData data)
        {
            var lines = BuildReceiptText(data).Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                lines[i] = lines[i].TrimEnd('\r');
            }

            // Collect every code unit used so the ToUnicode map covers the
            // whole document (Myanmar included).
            var used = new SortedSet<char>();
            foreach (var line in lines)
            {
                foreach (var c in line)
                {
                    used.Add(c);
                }
            }

            var content = new StringBuilder();
            content.Append("BT /F1 11 Tf 14 TL 36 806 Td\n");
            foreach (var line in lines)
            {
                content.Append('<').Append(ToUtf16BeHex(line)).Append("> Tj T*\n");
            }

            content.Append("ET\n");

            var toUnicode = new StringBuilder();
            toUnicode.Append("/CIDInit /ProcSet findresource begin\n");
            toUnicode.Append("12 dict begin\nbegincmap\n");
            toUnicode.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
            toUnicode.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
            toUnicode.Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
            var chars = new List<char>(used);
            for (var start = 0; start < chars.Count; start += 100)
            {
                var count = Math.Min(100, chars.Count - start);
                toUnicode.Append(count.ToString(CultureInfo.InvariantCulture))
                    .Append(" beginbfchar\n");
                for (var i = start; i < start + count; i++)
                {
                    var hex = ((int)chars[i]).ToString("X4", CultureInfo.InvariantCulture);
                    toUnicode.Append('<').Append(hex).Append("> <").Append(hex).Append(">\n");
                }

                toUnicode.Append("endbfchar\n");
            }

            toUnicode.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");

            var objects = new List<string>
            {
                "<< /Type /Catalog /Pages 2 0 R >>",
                "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
                "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] " +
                    "/Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
                "<< /Type /Font /Subtype /Type0 /BaseFont /MMNextReceipt " +
                    "/Encoding /Identity-H /DescendantFonts [6 0 R] /ToUnicode 7 0 R >>",
                StreamObject(content.ToString()),
                "<< /Type /Font /Subtype /CIDFontType2 /BaseFont /MMNextReceipt " +
                    "/CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> " +
                    "/FontDescriptor 8 0 R /DW 600 >>",
                StreamObject(toUnicode.ToString()),
                "<< /Type /FontDescriptor /FontName /MMNextReceipt /Flags 4 " +
                    "/FontBBox [0 -200 1000 900] /Ascent 800 /Descent -200 " +
                    "/CapHeight 700 /StemV 80 >>"
            };

            var pdf = new StringBuilder();
            pdf.Append("%PDF-1.4\n");
            var offsets = new List<int>();
            for (var i = 0; i < objects.Count; i++)
            {
                offsets.Add(Encoding.ASCII.GetByteCount(pdf.ToString()));
                pdf.Append((i + 1).ToString(CultureInfo.InvariantCulture))
                    .Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n");
            }

            var xrefOffset = Encoding.ASCII.GetByteCount(pdf.ToString());
            pdf.Append("xref\n0 ").Append((objects.Count + 1).ToString(CultureInfo.InvariantCulture))
                .Append('\n');
            pdf.Append("0000000000 65535 f \n");
            foreach (var offset in offsets)
            {
                pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            }

            pdf.Append("trailer\n<< /Size ")
                .Append((objects.Count + 1).ToString(CultureInfo.InvariantCulture))
                .Append(" /Root 1 0 R >>\nstartxref\n")
                .Append(xrefOffset.ToString(CultureInfo.InvariantCulture))
                .Append("\n%%EOF\n");
            return Encoding.ASCII.GetBytes(pdf.ToString());
        }

        private static string StreamObject(string stream)
            => "<< /Length " + Encoding.ASCII.GetByteCount(stream)
                .ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + stream + "endstream";

        private static string ToUtf16BeHex(string value)
        {
            var builder = new StringBuilder(value.Length * 4);
            foreach (var c in value)
            {
                builder.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }

            return builder.ToString();
        }

        private static void Validate(EReceiptData data)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (string.IsNullOrWhiteSpace(data.ShopName))
            {
                throw new ArgumentException("Shop name is required.", nameof(data));
            }

            if (string.IsNullOrWhiteSpace(data.InvoiceRef))
            {
                throw new ArgumentException("Invoice reference is required.", nameof(data));
            }
        }

        private static string Center(string value)
            => value.Length >= ReceiptWidth
                ? value
                : value.PadLeft((ReceiptWidth + value.Length) / 2);

        private static string Row(string left, string right)
        {
            var gap = ReceiptWidth - left.Length - right.Length;
            return gap < 1 ? left + " " + right : left + new string(' ', gap) + right;
        }

        private static string FormatMoney(decimal value)
            => value.ToString("#,##0.##", CultureInfo.InvariantCulture);

        private static string FormatQuantity(decimal value)
            => value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
