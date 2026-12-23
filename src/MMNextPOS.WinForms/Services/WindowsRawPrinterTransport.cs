using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;

namespace MMNextPOS.WinForms.Services
{
    /// <summary>
    /// Sends raw ESC/POS bytes to an installed Windows printer through
    /// the spooler RAW datatype (winspool.drv), bypassing the printer
    /// driver so thermal commands (cut, cash-drawer kick) reach the
    /// device untouched. The printer name must match the installed
    /// printer exactly, as configured in Printer Settings.
    /// </summary>
    public sealed class WindowsRawPrinterTransport : IRawPrinterTransport
    {
        public Task SendAsync(
            string printerName, byte[] data, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(printerName))
                throw new ArgumentException("Printer name is required.", nameof(printerName));
            ArgumentNullException.ThrowIfNull(data);
            cancellationToken.ThrowIfCancellationRequested();

            // Spooler calls are synchronous; keep them off the UI thread.
            return Task.Run(() => SendRaw(printerName, data), cancellationToken);
        }

        private static void SendRaw(string printerName, byte[] data)
        {
            if (!OpenPrinter(printerName, out var handle, IntPtr.Zero))
                throw new Win32Exception(Marshal.GetLastWin32Error(),
                    $"Cannot open printer '{printerName}'. Check the name in Printer Settings and that the printer is installed.");

            try
            {
                var docInfo = new DocInfo
                {
                    DocName = "MMNext POS Receipt",
                    DataType = "RAW"
                };
                if (StartDocPrinter(handle, 1, ref docInfo) == 0)
                    throw new Win32Exception(Marshal.GetLastWin32Error(),
                        $"Cannot start print job on '{printerName}'.");
                try
                {
                    if (!StartPagePrinter(handle))
                        throw new Win32Exception(Marshal.GetLastWin32Error(),
                            $"Cannot start print page on '{printerName}'.");

                    var unmanaged = Marshal.AllocCoTaskMem(data.Length);
                    try
                    {
                        Marshal.Copy(data, 0, unmanaged, data.Length);
                        if (!WritePrinter(handle, unmanaged, data.Length, out var written) ||
                            written != data.Length)
                        {
                            throw new Win32Exception(Marshal.GetLastWin32Error(),
                                $"Writing to printer '{printerName}' failed ({written}/{data.Length} bytes).");
                        }
                    }
                    finally
                    {
                        Marshal.FreeCoTaskMem(unmanaged);
                    }

                    EndPagePrinter(handle);
                }
                finally
                {
                    EndDocPrinter(handle);
                }
            }
            finally
            {
                ClosePrinter(handle);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DocInfo
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string DocName;
            [MarshalAs(UnmanagedType.LPWStr)] public string? OutputFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string DataType;
        }

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool OpenPrinter(
            string printerName, out IntPtr handle, IntPtr defaults);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool ClosePrinter(IntPtr handle);

        [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int StartDocPrinter(IntPtr handle, int level, ref DocInfo docInfo);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndDocPrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool StartPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool EndPagePrinter(IntPtr handle);

        [DllImport("winspool.drv", SetLastError = true)]
        private static extern bool WritePrinter(
            IntPtr handle, IntPtr buffer, int count, out int written);
    }
}
