using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Sends raw bytes to a named printer. The Windows implementation
    /// (WinForms project) uses the spooler RAW datatype; tests and
    /// dry-runs use <see cref="FileRawPrinterTransport"/>.
    /// </summary>
    public interface IRawPrinterTransport
    {
        Task SendAsync(string printerName, byte[] data, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Dry-run transport: writes each job to a .bin file instead of a
    /// printer, so routing can be verified without hardware.
    /// </summary>
    public sealed class FileRawPrinterTransport : IRawPrinterTransport
    {
        private readonly string _directory;

        public FileRawPrinterTransport() : this(
            Path.Combine(Path.GetTempPath(), "MMNextPOS-print-jobs"))
        {
        }

        public FileRawPrinterTransport(string directory)
        {
            _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        }

        public string DirectoryPath => _directory;

        public async Task SendAsync(string printerName, byte[] data, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(data);
            Directory.CreateDirectory(_directory);
            var safeName = string.Join("_", (printerName ?? "printer")
                .Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
            var path = Path.Combine(
                _directory, $"{safeName}-{DateTime.Now:yyyyMMdd-HHmmss-fff}.bin");
            await File.WriteAllBytesAsync(path, data, cancellationToken).ConfigureAwait(false);
        }
    }

    public enum PrintRouteStatus
    {
        /// <summary>Bytes were handed to the transport.</summary>
        Sent,
        /// <summary>No active PrinterSetting for the document type; caller should fall back (PDF/preview).</summary>
        NoPrinterConfigured,
        /// <summary>A printer is configured but sending failed (offline, wrong name, ...).</summary>
        Failed
    }

    public sealed record PrintRouteResult(
        PrintRouteStatus Status,
        string? PrinterName,
        int Copies,
        bool CashDrawerKicked,
        int ByteCount,
        string? Error)
    {
        public bool Sent => Status == PrintRouteStatus.Sent;
    }

    /// <summary>
    /// Routes a receipt to the configured thermal printer for its
    /// document type (PrinterSettings: default first), renders ESC/POS
    /// bytes, honours copies / auto-cut / cash-drawer settings and
    /// reports the outcome instead of throwing, so the caller can fall
    /// back to the PDF receipt when no printer is configured.
    /// </summary>
    public interface IReceiptPrintRouter
    {
        Task<PrintRouteResult> PrintReceiptAsync(
            ReceiptDocument document,
            string documentType = "Receipt",
            bool? openCashDrawer = null,
            CancellationToken cancellationToken = default);

        /// <summary>Send only the drawer-kick command to the routed printer.</summary>
        Task<PrintRouteResult> KickCashDrawerAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default);

        /// <summary>Print the ESC/POS test page on the routed printer.</summary>
        Task<PrintRouteResult> PrintTestPageAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default);

        /// <summary>The PrinterSetting a document type would route to, or null.</summary>
        Task<PrinterSetting?> ResolvePrinterAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default);
    }

    public sealed class ReceiptPrintRouter : IReceiptPrintRouter
    {
        private readonly IPrinterSettingService _printerSettings;
        private readonly IRawPrinterTransport _transport;

        public ReceiptPrintRouter(
            IPrinterSettingService printerSettings,
            IRawPrinterTransport transport)
        {
            _printerSettings = printerSettings ?? throw new ArgumentNullException(nameof(printerSettings));
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
        }

        public async Task<PrinterSetting?> ResolvePrinterAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default)
        {
            var candidates = await _printerSettings
                .GetByDocumentTypeAsync(documentType, cancellationToken)
                .ConfigureAwait(false);
            // GetByDocumentTypeAsync already orders default-first; keep
            // the explicit pick so routing is correct even if that changes.
            return candidates
                .Where(p => p.IsActive && !p.IsDeleted &&
                            !string.IsNullOrWhiteSpace(p.PrinterName) &&
                            !IsVirtualPrinter(p.PrinterName))
                .OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.Name)
                .FirstOrDefault();
        }

        /// <summary>
        /// Virtual document printers cannot render ESC/POS; routing to
        /// one would silently swallow the receipt (the seeded default
        /// is "Microsoft Print to PDF"), so they count as unconfigured
        /// and the caller falls back to the PDF receipt.
        /// </summary>
        internal static bool IsVirtualPrinter(string printerName) =>
            printerName.Contains("Print to PDF", StringComparison.OrdinalIgnoreCase) ||
            printerName.Contains("OneNote", StringComparison.OrdinalIgnoreCase) ||
            printerName.Contains("XPS", StringComparison.OrdinalIgnoreCase) ||
            printerName.Contains("Fax", StringComparison.OrdinalIgnoreCase);

        public async Task<PrintRouteResult> PrintReceiptAsync(
            ReceiptDocument document,
            string documentType = "Receipt",
            bool? openCashDrawer = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(document);
            var setting = await ResolvePrinterAsync(documentType, cancellationToken)
                .ConfigureAwait(false);
            if (setting == null)
                return new PrintRouteResult(
                    PrintRouteStatus.NoPrinterConfigured, null, 0, false, 0, null);

            var options = EscPosOptions.FromPrinterSetting(setting, openCashDrawer);
            var bytes = EscPosReceiptBuilder.Build(document, options);
            return await SendCopiesAsync(setting, bytes, options.OpenCashDrawer, cancellationToken)
                .ConfigureAwait(false);
        }

        public async Task<PrintRouteResult> KickCashDrawerAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default)
        {
            var setting = await ResolvePrinterAsync(documentType, cancellationToken)
                .ConfigureAwait(false);
            if (setting == null)
                return new PrintRouteResult(
                    PrintRouteStatus.NoPrinterConfigured, null, 0, false, 0, null);

            var bytes = EscPosReceiptBuilder.CashDrawerKick(
                EscPosOptions.FromPrinterSetting(setting, openCashDrawer: true));
            try
            {
                await _transport.SendAsync(setting.PrinterName, bytes, cancellationToken)
                    .ConfigureAwait(false);
                return new PrintRouteResult(
                    PrintRouteStatus.Sent, setting.PrinterName, 1, true, bytes.Length, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new PrintRouteResult(
                    PrintRouteStatus.Failed, setting.PrinterName, 0, false, bytes.Length, ex.Message);
            }
        }

        public async Task<PrintRouteResult> PrintTestPageAsync(
            string documentType = "Receipt",
            CancellationToken cancellationToken = default)
        {
            var setting = await ResolvePrinterAsync(documentType, cancellationToken)
                .ConfigureAwait(false);
            if (setting == null)
                return new PrintRouteResult(
                    PrintRouteStatus.NoPrinterConfigured, null, 0, false, 0, null);

            var options = EscPosOptions.FromPrinterSetting(setting, openCashDrawer: false);
            var bytes = EscPosReceiptBuilder.BuildTestPage(setting.PrinterName, options);
            return await SendCopiesAsync(setting, bytes, cashDrawerKicked: false, cancellationToken)
                .ConfigureAwait(false);
        }

        private async Task<PrintRouteResult> SendCopiesAsync(
            PrinterSetting setting, byte[] bytes, bool cashDrawerKicked,
            CancellationToken cancellationToken)
        {
            var copies = Math.Clamp(setting.Copies, 1, 20);
            try
            {
                for (var i = 0; i < copies; i++)
                {
                    await _transport.SendAsync(setting.PrinterName, bytes, cancellationToken)
                        .ConfigureAwait(false);
                }
                return new PrintRouteResult(
                    PrintRouteStatus.Sent, setting.PrinterName, copies,
                    cashDrawerKicked, bytes.Length * copies, null);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new PrintRouteResult(
                    PrintRouteStatus.Failed, setting.PrinterName, 0,
                    false, bytes.Length, ex.Message);
            }
        }
    }
}
