using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using MMNextPOS.Domain.Models;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class DeviceIntegrationTests
    {
        private static ReceiptDocument SampleDocument() => new()
        {
            ShopName = "Shwe Store",
            ShopAddress = "Yangon",
            Title = "Receipt",
            InvoiceNo = "INV-001",
            IssuedAt = new DateTime(2026, 12, 23, 10, 30, 0),
            CustomerName = "Aung Aung",
            Items = new[]
            {
                new ReceiptLineItem("Rice 5kg bag premium quality", 2m, 15000m, 30000m),
                new ReceiptLineItem("Tea", 1m, 500m, 500m)
            },
            SubTotal = 30500m,
            DiscountAmount = 500m,
            TotalAmount = 30000m,
            PaidAmount = 50000m,
            ChangeAmount = 20000m,
            PaymentMethod = "Cash"
        };

        private static bool Contains(byte[] haystack, params byte[] needle)
        {
            for (var i = 0; i + needle.Length <= haystack.Length; i++)
            {
                if (haystack.Skip(i).Take(needle.Length).SequenceEqual(needle))
                    return true;
            }
            return false;
        }

        [Fact]
        public void Build_StartsWithInit_AndContainsTextTotalsCutAndDrawerKick()
        {
            var bytes = EscPosReceiptBuilder.Build(SampleDocument(), new EscPosOptions
            {
                CharactersPerLine = 42,
                AutoCut = true,
                OpenCashDrawer = true
            });

            Assert.Equal(0x1B, bytes[0]); // ESC
            Assert.Equal((byte)'@', bytes[1]);
            var text = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Shwe Store", text);
            Assert.Contains("INV-001", text);
            Assert.Contains("30,000.00", text);
            Assert.Contains("TOTAL", text);
            Assert.True(Contains(bytes, 0x1B, (byte)'p', 0, 25, 250)); // drawer kick
            Assert.True(Contains(bytes, 0x1D, (byte)'V', 0x00)); // full cut
        }

        [Fact]
        public void Build_NoCutNoDrawer_OmitsCommands()
        {
            var bytes = EscPosReceiptBuilder.Build(SampleDocument(), new EscPosOptions
            {
                AutoCut = false,
                OpenCashDrawer = false
            });

            Assert.False(Contains(bytes, 0x1B, (byte)'p'));
            Assert.False(Contains(bytes, 0x1D, (byte)'V'));
        }

        [Fact]
        public void Build_NarrowPaper_WrapsLongItemNames()
        {
            var bytes = EscPosReceiptBuilder.Build(SampleDocument(), new EscPosOptions
            {
                CharactersPerLine = 32,
                AutoCut = false
            });
            // Strip ESC/GS control sequences (command + parameter
            // bytes), then every visible text line fits the paper.
            var visibleBytes = new List<byte>();
            for (var i = 0; i < bytes.Length; i++)
            {
                if (bytes[i] == 0x1B || bytes[i] == 0x1D)
                {
                    var cmd = i + 1 < bytes.Length ? bytes[i + 1] : (byte)0;
                    i += cmd == (byte)'@' ? 1 : cmd == (byte)'p' ? 5 : 2;
                    continue;
                }
                visibleBytes.Add(bytes[i]);
            }
            var lines = Encoding.UTF8.GetString(visibleBytes.ToArray()).Split('\n');
            Assert.All(lines, line =>
                Assert.True(line.Length <= 32, $"Line too wide: '{line}'"));
        }

        [Fact]
        public void CashDrawerKick_ClampsPinAndPulses()
        {
            var bytes = EscPosReceiptBuilder.CashDrawerKick(new EscPosOptions
            {
                CashDrawerPin = 9,
                CashDrawerPulseOn = 999,
                CashDrawerPulseOff = -5
            });
            Assert.Equal(new byte[] { 0x1B, (byte)'p', 1, 255, 0 }, bytes);
        }

        // ---------------- Router ----------------

        private sealed class FakePrinterSettings : IPrinterSettingService
        {
            public List<PrinterSetting> Settings { get; } = new();
            public Task<PrinterSetting?> GetByIdAsync(int id, CancellationToken ct = default) =>
                Task.FromResult(Settings.FirstOrDefault(s => s.Id == id));
            public Task<PrinterSetting?> GetByCodeAsync(string code, CancellationToken ct = default) =>
                Task.FromResult(Settings.FirstOrDefault(s => s.Code == code));
            public Task<IReadOnlyList<PrinterSetting>> GetAllAsync(CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyList<PrinterSetting>>(Settings);
            public Task<IReadOnlyList<PrinterSetting>> GetActiveAsync(CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyList<PrinterSetting>>(Settings.Where(s => s.IsActive).ToList());
            public Task<IReadOnlyList<PrinterSetting>> GetByDocumentTypeAsync(
                string documentType, CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyList<PrinterSetting>>(
                    Settings.Where(s => s.DocumentType == documentType).ToList());
            public Task<PrinterSetting?> GetDefaultAsync(string documentType, CancellationToken ct = default) =>
                Task.FromResult(Settings.FirstOrDefault(s => s.DocumentType == documentType && s.IsDefault));
            public Task<PrinterSetting> AddAsync(PrinterSetting s, CancellationToken ct = default) =>
                Task.FromResult(s);
            public Task UpdateAsync(PrinterSetting s, CancellationToken ct = default) => Task.CompletedTask;
            public Task DeleteAsync(int id, CancellationToken ct = default) => Task.CompletedTask;
            public Task<bool> SetDefaultAsync(int id, CancellationToken ct = default) => Task.FromResult(true);
        }

        private sealed class FakeTransport : IRawPrinterTransport
        {
            public List<(string Printer, byte[] Data)> Sent { get; } = new();
            public Exception? Failure { get; set; }
            public Task SendAsync(string printerName, byte[] data, CancellationToken ct = default)
            {
                if (Failure != null) throw Failure;
                Sent.Add((printerName, data));
                return Task.CompletedTask;
            }
        }

        [Fact]
        public async Task Router_NoPrinterConfigured_ReturnsFallbackStatus()
        {
            var router = new ReceiptPrintRouter(new FakePrinterSettings(), new FakeTransport());
            var result = await router.PrintReceiptAsync(SampleDocument());
            Assert.Equal(PrintRouteStatus.NoPrinterConfigured, result.Status);
            Assert.False(result.Sent);
        }

        [Fact]
        public async Task Router_PicksDefaultPrinter_AndHonoursCopies()
        {
            var settings = new FakePrinterSettings();
            settings.Settings.Add(new PrinterSetting
            {
                Id = 1, Name = "Backup", PrinterName = "POS-58", DocumentType = "Receipt",
                IsActive = true, IsDefault = false, Copies = 1
            });
            settings.Settings.Add(new PrinterSetting
            {
                Id = 2, Name = "Main", PrinterName = "POS-80", DocumentType = "Receipt",
                IsActive = true, IsDefault = true, Copies = 2, OpenCashDrawer = true
            });
            var transport = new FakeTransport();
            var router = new ReceiptPrintRouter(settings, transport);

            var result = await router.PrintReceiptAsync(SampleDocument());

            Assert.True(result.Sent);
            Assert.Equal("POS-80", result.PrinterName);
            Assert.Equal(2, result.Copies);
            Assert.True(result.CashDrawerKicked);
            Assert.Equal(2, transport.Sent.Count);
            Assert.All(transport.Sent, job => Assert.Equal("POS-80", job.Printer));
        }

        [Fact]
        public async Task Router_TransportFailure_ReturnsFailedNotThrow()
        {
            var settings = new FakePrinterSettings();
            settings.Settings.Add(new PrinterSetting
            {
                Name = "Main", PrinterName = "POS-80", DocumentType = "Receipt", IsActive = true
            });
            var transport = new FakeTransport { Failure = new InvalidOperationException("offline") };
            var router = new ReceiptPrintRouter(settings, transport);

            var result = await router.KickCashDrawerAsync();

            Assert.Equal(PrintRouteStatus.Failed, result.Status);
            Assert.Contains("offline", result.Error);
        }

        [Fact]
        public async Task Router_KickCashDrawer_SendsOnlyKickBytes()
        {
            var settings = new FakePrinterSettings();
            settings.Settings.Add(new PrinterSetting
            {
                Name = "Main", PrinterName = "POS-80", DocumentType = "Receipt", IsActive = true
            });
            var transport = new FakeTransport();
            var router = new ReceiptPrintRouter(settings, transport);

            var result = await router.KickCashDrawerAsync();

            Assert.True(result.Sent);
            Assert.Single(transport.Sent);
            Assert.Equal(5, transport.Sent[0].Data.Length);
            Assert.Equal(0x1B, transport.Sent[0].Data[0]);
        }

        // ---------------- Scanner ----------------

        private static List<ScannerKeystroke> Burst(string text, long intervalMs)
        {
            var list = new List<ScannerKeystroke>();
            for (var i = 0; i < text.Length; i++)
                list.Add(new ScannerKeystroke(text[i], i * intervalMs));
            return list;
        }

        [Fact]
        public void Scanner_FastBurst_IsDetected()
        {
            var code = BarcodeScannerInput.TryExtractCode(
                Burst("8851234567890", 8), ScannerSettings.Default);
            Assert.Equal("8851234567890", code);
        }

        [Fact]
        public void Scanner_HumanTyping_IsRejected()
        {
            var code = BarcodeScannerInput.TryExtractCode(
                Burst("8851234567890", 180), ScannerSettings.Default);
            Assert.Null(code);
        }

        [Fact]
        public void Scanner_PrefixSuffix_AreStrippedAndRequired()
        {
            var settings = ScannerSettings.Default with { Prefix = "~", Suffix = "#" };
            Assert.Equal("123456",
                BarcodeScannerInput.TryExtractCode(Burst("~123456#", 8), settings));
            Assert.Null(BarcodeScannerInput.TryExtractCode(Burst("123456", 8), settings));
        }

        [Fact]
        public void Scanner_TooShortOrDisabled_IsRejected()
        {
            Assert.Null(BarcodeScannerInput.TryExtractCode(
                Burst("123", 8), ScannerSettings.Default));
            Assert.Null(BarcodeScannerInput.TryExtractCode(
                Burst("12345678", 8), ScannerSettings.Default with { Enabled = false }));
        }
    }
}
