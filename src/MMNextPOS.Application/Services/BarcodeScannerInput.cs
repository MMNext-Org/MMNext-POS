using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Domain.Models;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Keyboard-wedge barcode scanner preferences. Scanners "type" the
    /// code far faster than a human and usually finish with Enter, so
    /// detection is timing-based (see <see cref="BarcodeScannerInput"/>).
    /// Persisted as SystemSetting rows under the Scanner.* keys.
    /// </summary>
    public sealed record ScannerSettings
    {
        public bool Enabled { get; init; } = true;
        /// <summary>Optional prefix the scanner sends before the code (stripped).</summary>
        public string Prefix { get; init; } = string.Empty;
        /// <summary>Optional suffix the scanner sends after the code (stripped).</summary>
        public string Suffix { get; init; } = string.Empty;
        /// <summary>Terminator key: "Enter", "Tab" or "None".</summary>
        public string Terminator { get; init; } = "Enter";
        public int MinLength { get; init; } = 4;
        /// <summary>Max average milliseconds between keys for a scan burst.</summary>
        public int MaxAverageKeyIntervalMs { get; init; } = 50;
        public bool BeepOnScan { get; init; } = true;

        public static ScannerSettings Default => new();

        public ScannerSettings Normalized() => this with
        {
            Prefix = Prefix ?? string.Empty,
            Suffix = Suffix ?? string.Empty,
            Terminator = Terminator is "Enter" or "Tab" or "None" ? Terminator : "Enter",
            MinLength = Math.Clamp(MinLength, 1, 64),
            MaxAverageKeyIntervalMs = Math.Clamp(MaxAverageKeyIntervalMs, 5, 500)
        };
    }

    /// <summary>One keystroke with the time it arrived (milliseconds, any epoch).</summary>
    public readonly record struct ScannerKeystroke(char Key, long TimestampMs);

    /// <summary>
    /// Detects keyboard-wedge scans from a keystroke stream: a burst of
    /// at least MinLength characters arriving faster than a human types,
    /// optionally wrapped in the configured prefix/suffix. Pure logic,
    /// unit-tested; the Devices page uses it for its test-scan box and
    /// sale forms can feed it KeyPress events the same way.
    /// </summary>
    public static class BarcodeScannerInput
    {
        /// <summary>
        /// Returns the scanned code when the keystrokes look like a
        /// scanner burst, otherwise null (human typing / too short).
        /// The terminator key itself is not part of the keystrokes.
        /// </summary>
        public static string? TryExtractCode(
            IReadOnlyList<ScannerKeystroke> keystrokes, ScannerSettings settings)
        {
            ArgumentNullException.ThrowIfNull(keystrokes);
            ArgumentNullException.ThrowIfNull(settings);
            settings = settings.Normalized();
            if (!settings.Enabled || keystrokes.Count == 0)
                return null;

            var text = new string(keystrokes.Select(k => k.Key).ToArray());
            if (settings.Prefix.Length > 0)
            {
                if (!text.StartsWith(settings.Prefix, StringComparison.Ordinal))
                    return null;
                text = text[settings.Prefix.Length..];
            }
            if (settings.Suffix.Length > 0)
            {
                if (!text.EndsWith(settings.Suffix, StringComparison.Ordinal))
                    return null;
                text = text[..^settings.Suffix.Length];
            }

            text = text.Trim();
            if (text.Length < settings.MinLength)
                return null;

            if (keystrokes.Count > 1)
            {
                var spanMs = keystrokes[^1].TimestampMs - keystrokes[0].TimestampMs;
                var averageMs = (double)spanMs / (keystrokes.Count - 1);
                if (averageMs > settings.MaxAverageKeyIntervalMs)
                    return null;
            }

            return text;
        }
    }

    /// <summary>Loads/saves <see cref="ScannerSettings"/> via SystemSetting rows.</summary>
    public interface IScannerSettingsService
    {
        Task<ScannerSettings> GetAsync(CancellationToken cancellationToken = default);
        Task SaveAsync(ScannerSettings settings, CancellationToken cancellationToken = default);
    }

    public sealed class ScannerSettingsService : IScannerSettingsService
    {
        public const string Category = "Scanner";
        public const string EnabledKey = "Scanner.Enabled";
        public const string PrefixKey = "Scanner.Prefix";
        public const string SuffixKey = "Scanner.Suffix";
        public const string TerminatorKey = "Scanner.Terminator";
        public const string MinLengthKey = "Scanner.MinLength";
        public const string MaxAverageKeyIntervalMsKey = "Scanner.MaxAverageKeyIntervalMs";
        public const string BeepOnScanKey = "Scanner.BeepOnScan";

        private readonly ISystemSettingService _settings;

        public ScannerSettingsService(ISystemSettingService settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public async Task<ScannerSettings> GetAsync(CancellationToken cancellationToken = default)
        {
            var rows = await _settings.GetByCategoryAsync(Category, cancellationToken)
                .ConfigureAwait(false);
            var map = rows
                .Where(r => !string.IsNullOrEmpty(r.Key))
                .GroupBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Value ?? string.Empty,
                    StringComparer.OrdinalIgnoreCase);
            var defaults = ScannerSettings.Default;

            string Get(string key, string fallback) =>
                map.TryGetValue(key, out var value) ? value : fallback;
            bool GetBool(string key, bool fallback) =>
                bool.TryParse(Get(key, string.Empty), out var parsed) ? parsed : fallback;
            int GetInt(string key, int fallback) =>
                int.TryParse(Get(key, string.Empty), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out var parsed) ? parsed : fallback;

            return new ScannerSettings
            {
                Enabled = GetBool(EnabledKey, defaults.Enabled),
                Prefix = Get(PrefixKey, defaults.Prefix),
                Suffix = Get(SuffixKey, defaults.Suffix),
                Terminator = Get(TerminatorKey, defaults.Terminator),
                MinLength = GetInt(MinLengthKey, defaults.MinLength),
                MaxAverageKeyIntervalMs = GetInt(
                    MaxAverageKeyIntervalMsKey, defaults.MaxAverageKeyIntervalMs),
                BeepOnScan = GetBool(BeepOnScanKey, defaults.BeepOnScan)
            }.Normalized();
        }

        public async Task SaveAsync(
            ScannerSettings settings, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(settings);
            settings = settings.Normalized();
            var values = new (string Key, string Value, string Description)[]
            {
                (EnabledKey, settings.Enabled.ToString(), "Barcode scanner input enabled"),
                (PrefixKey, settings.Prefix, "Scanner prefix stripped from scans"),
                (SuffixKey, settings.Suffix, "Scanner suffix stripped from scans"),
                (TerminatorKey, settings.Terminator, "Scanner terminator key (Enter/Tab/None)"),
                (MinLengthKey, settings.MinLength.ToString(CultureInfo.InvariantCulture),
                    "Minimum scanned code length"),
                (MaxAverageKeyIntervalMsKey,
                    settings.MaxAverageKeyIntervalMs.ToString(CultureInfo.InvariantCulture),
                    "Max average ms between scanner keystrokes"),
                (BeepOnScanKey, settings.BeepOnScan.ToString(), "Beep when a scan is accepted")
            };

            foreach (var (key, value, description) in values)
            {
                var existing = await _settings.GetByKeyAsync(key, cancellationToken)
                    .ConfigureAwait(false);
                if (existing == null)
                {
                    await _settings.AddAsync(new SystemSetting
                    {
                        Key = key,
                        Value = value,
                        Category = Category,
                        Description = description
                    }, cancellationToken).ConfigureAwait(false);
                }
                else if (!string.Equals(existing.Value, value, StringComparison.Ordinal))
                {
                    existing.Value = value;
                    existing.Category = Category;
                    await _settings.UpdateAsync(existing, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }
    }
}
