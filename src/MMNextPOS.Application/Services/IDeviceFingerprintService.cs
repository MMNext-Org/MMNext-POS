namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Stable description of a device used for license binding.
    /// <see cref="CpuId"/>, <see cref="HardDiskSerial"/> and
    /// <see cref="MotherboardSerialHash"/> carry SHA-256 hashes of the raw
    /// hardware serials (never the raw values), or <c>null</c> when the
    /// serial could not be read (non-Windows, WMI unavailable, OEM
    /// placeholder serial).
    /// </summary>
    public sealed record DeviceFingerprint(
        string Hash,
        string MachineName,
        string MacAddress,
        string? CpuId,
        string? HardDiskSerial,
        string OsVersion,
        string? MotherboardSerialHash = null);

    /// <summary>
    /// Computes a stable device fingerprint and exposes the raw components.
    /// </summary>
    public interface IDeviceFingerprintService
    {
        /// <summary>
        /// Returns the device fingerprint for the current machine. The hash is
        /// deterministic for the same machine (MAC + hostname + OS).
        /// </summary>
        DeviceFingerprint GetCurrent();
    }
}
