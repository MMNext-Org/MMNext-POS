using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>One printed line item on a thermal receipt.</summary>
    public sealed record ReceiptLineItem(string Name, decimal Quantity, decimal UnitPrice, decimal LineTotal);

    /// <summary>
    /// Plain receipt content, independent of how it is printed. The
    /// ESC/POS builder renders it for thermal printers; the existing
    /// PDF report remains the fallback for A4/preview.
    /// </summary>
    public sealed class ReceiptDocument
    {
        public string ShopName { get; init; } = "MMNext POS";
        public string? ShopAddress { get; init; }
        public string? ShopPhone { get; init; }
        public string Title { get; init; } = "Receipt";
        public string? InvoiceNo { get; init; }
        public DateTime IssuedAt { get; init; } = DateTime.Now;
        public string? CustomerName { get; init; }
        public IReadOnlyList<ReceiptLineItem> Items { get; init; } = Array.Empty<ReceiptLineItem>();
        public decimal SubTotal { get; init; }
        public decimal DiscountAmount { get; init; }
        public decimal TaxAmount { get; init; }
        public decimal TotalAmount { get; init; }
        public decimal PaidAmount { get; init; }
        public decimal ChangeAmount { get; init; }
        public string? PaymentMethod { get; init; }
        public string Footer { get; init; } = "Thank you!";
    }

    /// <summary>ESC/POS rendering options, normally derived from a PrinterSetting.</summary>
    public sealed class EscPosOptions
    {
        /// <summary>Characters per line (58mm ≈ 32, 80mm ≈ 42-48).</summary>
        public int CharactersPerLine { get; init; } = 42;
        public bool AutoCut { get; init; } = true;
        public bool OpenCashDrawer { get; init; }
        /// <summary>Drawer connector pin: 0 = pin 2, 1 = pin 5 (ESC p m).</summary>
        public int CashDrawerPin { get; init; }
        /// <summary>Drawer pulse on-time in 2ms units (ESC p t1).</summary>
        public int CashDrawerPulseOn { get; init; } = 25;
        /// <summary>Drawer pulse off-time in 2ms units (ESC p t2).</summary>
        public int CashDrawerPulseOff { get; init; } = 250;
        public int FeedLinesBeforeCut { get; init; } = 3;
        /// <summary>
        /// Text encoding sent to the printer. UTF-8 works on printers
        /// with a UTF-8 code page; Myanmar glyphs still depend on the
        /// printer firmware, so the PDF receipt stays the fallback.
        /// </summary>
        public Encoding Encoding { get; init; } = new UTF8Encoding(false);

        public static EscPosOptions FromPrinterSetting(PrinterSetting setting, bool? openCashDrawer = null)
        {
            ArgumentNullException.ThrowIfNull(setting);
            return new EscPosOptions
            {
                CharactersPerLine = Math.Clamp(setting.CharactersPerLine, 16, 96),
                AutoCut = setting.AutoCut,
                OpenCashDrawer = openCashDrawer ?? setting.OpenCashDrawer
            };
        }
    }

    /// <summary>
    /// Builds raw ESC/POS bytes for thermal receipt printers, including
    /// the cash-drawer kick (ESC p) and auto-cut (GS V) commands.
    /// Pure and hardware-free so it is fully unit-testable; sending the
    /// bytes is the transport's job (see ReceiptPrintRouter).
    /// </summary>
    public static class EscPosReceiptBuilder
    {
        private const byte Esc = 0x1B;
        private const byte Gs = 0x1D;

        public static byte[] Build(ReceiptDocument document, EscPosOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(document);
            options ??= new EscPosOptions();
            var width = Math.Clamp(options.CharactersPerLine, 16, 96);

            using var stream = new MemoryStream();
            void Raw(params byte[] bytes) => stream.Write(bytes, 0, bytes.Length);
            void Text(string text) => Raw(options.Encoding.GetBytes(text));
            void Line(string text = "")
            {
                Text(text);
                Raw((byte)'\n');
            }
            void Align(int mode) => Raw(Esc, (byte)'a', (byte)mode); // 0 left, 1 center, 2 right
            void Bold(bool on) => Raw(Esc, (byte)'E', (byte)(on ? 1 : 0));
            void DoubleSize(bool on) => Raw(Gs, (byte)'!', (byte)(on ? 0x11 : 0x00));
            string Divider() => new('-', width);

            Raw(Esc, (byte)'@'); // initialize

            Align(1);
            Bold(true);
            DoubleSize(true);
            Line(Truncate(document.ShopName, width / 2));
            DoubleSize(false);
            Bold(false);
            if (!string.IsNullOrWhiteSpace(document.ShopAddress))
                foreach (var line in Wrap(document.ShopAddress, width)) Line(line);
            if (!string.IsNullOrWhiteSpace(document.ShopPhone))
                Line(Truncate(document.ShopPhone, width));
            Bold(true);
            Line(Truncate(document.Title, width));
            Bold(false);
            Align(0);
            Line(Divider());

            if (!string.IsNullOrWhiteSpace(document.InvoiceNo))
                Line(Truncate($"Invoice: {document.InvoiceNo}", width));
            Line(document.IssuedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            if (!string.IsNullOrWhiteSpace(document.CustomerName))
                Line(Truncate($"Customer: {document.CustomerName}", width));
            Line(Divider());

            foreach (var item in document.Items)
            {
                foreach (var line in Wrap(item.Name, width)) Line(line);
                var left = $"  {FormatQty(item.Quantity)} x {Money(item.UnitPrice)}";
                Line(Justify(left, Money(item.LineTotal), width));
            }
            Line(Divider());

            Line(Justify("Subtotal", Money(document.SubTotal), width));
            if (document.DiscountAmount != 0m)
                Line(Justify("Discount", "-" + Money(document.DiscountAmount), width));
            if (document.TaxAmount != 0m)
                Line(Justify("Tax", Money(document.TaxAmount), width));
            Bold(true);
            DoubleSize(true);
            Line(Justify("TOTAL", Money(document.TotalAmount), width / 2));
            DoubleSize(false);
            Bold(false);
            if (document.PaidAmount != 0m)
                Line(Justify("Paid", Money(document.PaidAmount), width));
            if (document.ChangeAmount != 0m)
                Line(Justify("Change", Money(document.ChangeAmount), width));
            if (!string.IsNullOrWhiteSpace(document.PaymentMethod))
                Line(Truncate($"Payment: {document.PaymentMethod}", width));
            Line(Divider());

            Align(1);
            foreach (var line in Wrap(document.Footer, width)) Line(line);
            Align(0);

            for (var i = 0; i < Math.Max(0, options.FeedLinesBeforeCut); i++)
                Line();

            if (options.OpenCashDrawer)
                Raw(CashDrawerKick(options));
            if (options.AutoCut)
                Raw(Gs, (byte)'V', 0x00); // full cut

            return stream.ToArray();
        }

        /// <summary>Standalone drawer-kick bytes (ESC p m t1 t2), no printing.</summary>
        public static byte[] CashDrawerKick(EscPosOptions? options = null)
        {
            options ??= new EscPosOptions();
            return new[]
            {
                Esc, (byte)'p',
                (byte)Math.Clamp(options.CashDrawerPin, 0, 1),
                (byte)Math.Clamp(options.CashDrawerPulseOn, 0, 255),
                (byte)Math.Clamp(options.CashDrawerPulseOff, 0, 255)
            };
        }

        /// <summary>Short test page used by the Devices settings page.</summary>
        public static byte[] BuildTestPage(string printerName, EscPosOptions? options = null)
        {
            return Build(new ReceiptDocument
            {
                ShopName = "MMNext POS",
                Title = "Printer Test",
                InvoiceNo = "TEST",
                Items = new[]
                {
                    new ReceiptLineItem("Test item", 1m, 1000m, 1000m)
                },
                SubTotal = 1000m,
                TotalAmount = 1000m,
                PaidAmount = 1000m,
                PaymentMethod = "Cash",
                Footer = $"Printer: {printerName}"
            }, options);
        }

        internal static string Money(decimal amount) =>
            amount.ToString("#,##0.00", CultureInfo.InvariantCulture);

        internal static string FormatQty(decimal quantity) =>
            quantity == Math.Truncate(quantity)
                ? ((long)quantity).ToString(CultureInfo.InvariantCulture)
                : quantity.ToString("0.###", CultureInfo.InvariantCulture);

        internal static string Truncate(string text, int width) =>
            text.Length <= width ? text : text[..Math.Max(0, width)];

        internal static string Justify(string left, string right, int width)
        {
            if (left.Length + right.Length + 1 > width)
                left = Truncate(left, Math.Max(0, width - right.Length - 1));
            return left + new string(' ', Math.Max(1, width - left.Length - right.Length)) + right;
        }

        internal static IEnumerable<string> Wrap(string text, int width)
        {
            foreach (var paragraph in text.Replace("\r\n", "\n").Split('\n'))
            {
                var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0)
                {
                    yield return string.Empty;
                    continue;
                }

                var line = string.Empty;
                foreach (var original in words)
                {
                    var word = original;
                    // A single word longer than the paper is hard-split.
                    while (word.Length > width)
                    {
                        if (line.Length > 0)
                        {
                            yield return line;
                            line = string.Empty;
                        }
                        yield return word[..width];
                        word = word[width..];
                    }
                    var candidate = line.Length == 0 ? word : line + " " + word;
                    if (candidate.Length <= width)
                    {
                        line = candidate;
                    }
                    else
                    {
                        yield return line;
                        line = word;
                    }
                }
                if (line.Length > 0)
                    yield return line;
            }
        }
    }
}
