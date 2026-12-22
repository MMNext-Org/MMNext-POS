using System;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Device fingerprint for license binding. The hash stays the legacy
    /// SHA-256 of <c>MAC|MachineName|OS</c> so devices bound by older
    /// builds keep matching. On Windows the motherboard serial
    /// (Win32_BaseBoard), the primary fixed-disk serial (Win32_DiskDrive)
    /// and the CPU id (Win32_Processor) are also captured via WMI and
    /// exposed only as SHA-256 hashes — raw serials are never stored or
    /// logged. Any WMI failure (non-Windows, service down, OEM placeholder
    /// serial) falls back to <c>null</c> for that component.
    /// </summary>
    public sealed class DeviceFingerprintService : IDeviceFingerprintService
    {
        public DeviceFingerprint GetCurrent()
        {
            var machineName = SafeMachineName();
            var mac = PrimaryMacAddress();
            var os = RuntimeInformation.OSDescription;

            var canonical = string.Join("|", mac, machineName, os);
            var hash = Sha256Hex(canonical);

            string? motherboardHash = null;
            string? diskHash = null;
            string? cpuHash = null;
            if (OperatingSystem.IsWindows())
            {
                // Guard the whole WMI section, not just each query: if
                // System.Management itself cannot load/JIT (stale or
                // partial build output), the failure surfaces at this
                // call site, outside the per-query try/catch blocks.
                // Serial capture must never block startup/registration.
                try
                {
                    motherboardHash = HashSerial(ReadWmiSerial(
                        "SELECT SerialNumber FROM Win32_BaseBoard", "SerialNumber"));
                    diskHash = HashSerial(ReadDiskSerial());
                    cpuHash = HashSerial(ReadWmiSerial(
                        "SELECT ProcessorId FROM Win32_Processor", "ProcessorId"));
                }
                catch
                {
                    motherboardHash = null;
                    diskHash = null;
                    cpuHash = null;
                }
            }

            return new DeviceFingerprint(
                Hash: hash,
                MachineName: machineName,
                MacAddress: mac,
                CpuId: cpuHash,
                HardDiskSerial: diskHash,
                OsVersion: os,
                MotherboardSerialHash: motherboardHash);
        }

        private static string Sha256Hex(string value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

        private static string? HashSerial(string? rawSerial)
        {
            var serial = NormalizeSerial(rawSerial);
            return serial == null ? null : Sha256Hex(serial);
        }

        /// <summary>
        /// Trims a raw hardware serial and rejects the placeholder values
        /// OEM firmware commonly reports instead of a real serial.
        /// </summary>
        public static string? NormalizeSerial(string? rawSerial)
        {
            if (string.IsNullOrWhiteSpace(rawSerial))
            {
                return null;
            }

            var serial = rawSerial.Trim().TrimEnd('.');
            if (serial.Length < 4)
            {
                return null;
            }

            string[] placeholders =
            {
                "None",
                "N/A",
                "NA",
                "Unknown",
                "Default string",
                "To be filled by O.E.M",
                "To Be Filled By O.E.M",
                "System Serial Number",
                "0123456789",
                "00000000",
                "FFFFFFFF"
            };
            foreach (var placeholder in placeholders)
            {
                if (string.Equals(serial, placeholder, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
            }

            if (serial.All(c => c == '0'))
            {
                return null;
            }

            return serial.ToUpperInvariant();
        }

        [SupportedOSPlatform("windows")]
        private static string? ReadWmiSerial(string query, string property)
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(query);
                foreach (ManagementObject item in searcher.Get())
                {
                    using (item)
                    {
                        var value = item[property]?.ToString();
                        if (NormalizeSerial(value) != null)
                        {
                            return value;
                        }
                    }
                }
            }
            catch
            {
                // WMI unavailable / access denied: caller falls back to null.
            }

            return null;
        }

        [SupportedOSPlatform("windows")]
        private static string? ReadDiskSerial()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    "SELECT SerialNumber, InterfaceType, MediaType FROM Win32_DiskDrive");
                string? fallback = null;
                foreach (ManagementObject drive in searcher.Get())
                {
                    using (drive)
                    {
                        var serial = drive["SerialNumber"]?.ToString();
                        if (NormalizeSerial(serial) == null)
                        {
                            continue;
                        }

                        var interfaceType = drive["InterfaceType"]?.ToString() ?? string.Empty;
                        var mediaType = drive["MediaType"]?.ToString() ?? string.Empty;
                        var isFixed = mediaType.Contains("Fixed", StringComparison.OrdinalIgnoreCase)
                                      || (!interfaceType.Equals("USB", StringComparison.OrdinalIgnoreCase)
                                          && !mediaType.Contains("Removable", StringComparison.OrdinalIgnoreCase));
                        if (isFixed)
                        {
                            return serial;
                        }

                        fallback ??= serial;
                    }
                }

                return fallback;
            }
            catch
            {
                return null;
            }
        }

        private static string SafeMachineName()
        {
            try
            {
                return Environment.MachineName;
            }
            catch
            {
                return "UNKNOWN";
            }
        }

        private static string PrimaryMacAddress()
        {
            try
            {
                var nic = NetworkInterface
                    .GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up
                                && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                                && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel
                                && !n.Description.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase)
                                && !n.Description.Contains("Virtual", StringComparison.OrdinalIgnoreCase)
                                && !n.Description.Contains("VPN", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(n => n.Speed)
                    .FirstOrDefault();

                if (nic == null)
                {
                    return "00:00:00:00:00:00";
                }

                var bytes = nic.GetPhysicalAddress()?.GetAddressBytes();
                if (bytes == null || bytes.Length == 0)
                {
                    return "00:00:00:00:00:00";
                }

                return string.Join(":", bytes.Select(b => b.ToString("X2")));
            }
            catch
            {
                return "00:00:00:00:00:00";
            }
        }
    }
}
