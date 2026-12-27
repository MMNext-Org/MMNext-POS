using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Auto-update configuration, bound from the "Update" section of
    /// appsettings.json. Updates come from GitHub Releases of the POS repo
    /// (release.yml publishes a self-contained win-x64 ZIP per v*.*.* tag).
    /// </summary>
    public sealed class UpdateOptions
    {
        public const string SectionName = "Update";

        public bool Enabled { get; set; } = true;
        public string Repository { get; set; } = "MMNext-Org/MMNext-POS";

        /// <summary>Preferred asset name fragment; the first .zip asset wins otherwise.</summary>
        public string PreferredAssetFragment { get; set; } = "win-x64";
    }

    public enum UpdateCheckStatus
    {
        Disabled,
        UpToDate,
        UpdateAvailable,
        CheckFailed
    }

    public sealed class UpdateCheckResult
    {
        public UpdateCheckStatus Status { get; set; }
        public string CurrentVersion { get; set; } = "";
        public string? LatestVersion { get; set; }
        public string? ReleaseNotes { get; set; }
        public string? ReleasePageUrl { get; set; }
        public string? AssetName { get; set; }
        public string? DownloadUrl { get; set; }
        public long AssetSizeBytes { get; set; }

        /// <summary>
        /// Expected SHA-256 (lowercase hex) from the release notes or a
        /// checksum asset, when the release publishes one. Null means the
        /// release has no checksum to verify against.
        /// </summary>
        public string? ExpectedSha256 { get; set; }

        public string? Error { get; set; }
    }

    /// <summary>
    /// Startup update check against GitHub Releases. Safety rules: checking
    /// never throws (offline shops keep selling), downloading only happens
    /// on explicit user action, the checksum is verified when published,
    /// and nothing is ever installed silently — the caller shows
    /// <see cref="BuildPromptMessage"/> and the user runs the installer /
    /// replaces the folder themselves, keeping the previous version
    /// runnable until they choose to switch.
    /// </summary>
    public interface IAutoUpdateService
    {
        Task<UpdateCheckResult> CheckForUpdateAsync(
            string currentVersion, CancellationToken cancellationToken = default);

        /// <summary>
        /// Downloads the release asset into <paramref name="destinationDirectory"/>
        /// and verifies its SHA-256 when one is published. Returns the file
        /// path. Throws on network failure or checksum mismatch (the partial
        /// / mismatched file is deleted). Never executes the download.
        /// </summary>
        Task<string> DownloadAndVerifyAsync(
            UpdateCheckResult update, string destinationDirectory,
            CancellationToken cancellationToken = default);

        string BuildPromptMessage(UpdateCheckResult update);
    }

    public sealed class AutoUpdateService : IAutoUpdateService
    {
        private static readonly Regex Sha256Pattern = new Regex(
            "\\b[0-9a-fA-F]{64}\\b", RegexOptions.Compiled);

        private readonly UpdateOptions _options;
        private readonly HttpClient _client;

        public AutoUpdateService(IOptions<UpdateOptions> options)
            : this(options, null)
        {
        }

        public AutoUpdateService(IOptions<UpdateOptions> options, HttpClient? client)
        {
            _options = (options ?? throw new ArgumentNullException(nameof(options))).Value
                ?? new UpdateOptions();
            _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        }

        public async Task<UpdateCheckResult> CheckForUpdateAsync(
            string currentVersion, CancellationToken cancellationToken = default)
        {
            var result = new UpdateCheckResult { CurrentVersion = currentVersion ?? "" };
            if (!_options.Enabled)
            {
                result.Status = UpdateCheckStatus.Disabled;
                return result;
            }

            try
            {
                var url = "https://api.github.com/repos/" + _options.Repository.Trim()
                    + "/releases/latest";
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.UserAgent.ParseAdd("MMNextPOS-AutoUpdate");
                request.Headers.Accept.ParseAdd("application/vnd.github+json");

                using var response = await _client
                    .SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    result.Status = UpdateCheckStatus.CheckFailed;
                    result.Error = "GitHub Releases returned HTTP "
                        + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture) + ".";
                    return result;
                }

                var json = await response.Content
                    .ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                result.LatestVersion = GetString(root, "tag_name")?.TrimStart('v', 'V');
                result.ReleaseNotes = GetString(root, "body");
                result.ReleasePageUrl = GetString(root, "html_url");

                if (string.IsNullOrWhiteSpace(result.LatestVersion)
                    || !IsNewerVersion(result.LatestVersion, currentVersion))
                {
                    result.Status = UpdateCheckStatus.UpToDate;
                    return result;
                }

                var assets = ReadAssets(root);
                var asset = PickAsset(assets);
                if (asset == null)
                {
                    result.Status = UpdateCheckStatus.CheckFailed;
                    result.Error = "Latest release has no downloadable .zip asset.";
                    return result;
                }

                result.AssetName = asset.Value.Name;
                result.DownloadUrl = asset.Value.Url;
                result.AssetSizeBytes = asset.Value.Size;
                result.ExpectedSha256 = FindChecksumInText(result.ReleaseNotes, asset.Value.Name)
                    ?? await FetchChecksumAssetAsync(assets, asset.Value.Name, cancellationToken)
                        .ConfigureAwait(false);
                result.Status = UpdateCheckStatus.UpdateAvailable;
                return result;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                // A failed check must never block the POS from starting.
                result.Status = UpdateCheckStatus.CheckFailed;
                result.Error = ex.Message;
                return result;
            }
        }

        public async Task<string> DownloadAndVerifyAsync(
            UpdateCheckResult update, string destinationDirectory,
            CancellationToken cancellationToken = default)
        {
            if (update == null)
            {
                throw new ArgumentNullException(nameof(update));
            }

            if (update.Status != UpdateCheckStatus.UpdateAvailable
                || string.IsNullOrWhiteSpace(update.DownloadUrl)
                || string.IsNullOrWhiteSpace(update.AssetName))
            {
                throw new InvalidOperationException("No downloadable update is available.");
            }

            Directory.CreateDirectory(destinationDirectory);
            var destination = Path.Combine(
                destinationDirectory, Path.GetFileName(update.AssetName));

            using var request = new HttpRequestMessage(HttpMethod.Get, update.DownloadUrl);
            request.Headers.UserAgent.ParseAdd("MMNextPOS-AutoUpdate");
            using var response = await _client
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                .ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            try
            {
                await using (var source = await response.Content
                    .ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
                await using (var target = new FileStream(
                    destination, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    await source.CopyToAsync(target, cancellationToken).ConfigureAwait(false);
                }

                if (!string.IsNullOrWhiteSpace(update.ExpectedSha256))
                {
                    var actual = await ComputeSha256Async(destination, cancellationToken)
                        .ConfigureAwait(false);
                    if (!string.Equals(actual, update.ExpectedSha256.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidDataException(
                            "Downloaded update failed SHA-256 verification and was deleted. " +
                            "Expected " + update.ExpectedSha256 + ", got " + actual + ".");
                    }
                }
            }
            catch
            {
                TryDelete(destination);
                throw;
            }

            return destination;
        }

        public string BuildPromptMessage(UpdateCheckResult update)
        {
            if (update == null || update.Status != UpdateCheckStatus.UpdateAvailable)
            {
                return "MMNext POS is up to date.";
            }

            var sizeMb = update.AssetSizeBytes > 0
                ? " (" + (update.AssetSizeBytes / 1024d / 1024d)
                    .ToString("0.0", CultureInfo.InvariantCulture) + " MB)"
                : "";
            return "MMNext POS " + update.LatestVersion + " is available (you have "
                + update.CurrentVersion + ")" + sizeMb + ". Download it now? " +
                "Nothing will be installed automatically — you choose when to update, " +
                "and your current version keeps working until then.";
        }

        /// <summary>
        /// SemVer-ish comparison: numeric core first, a release beats a
        /// prerelease of the same core, build metadata (+...) is ignored.
        /// Unparseable versions are never considered newer.
        /// </summary>
        public static bool IsNewerVersion(string? candidate, string? current)
        {
            if (!TryParseVersion(candidate, out var candidateCore, out var candidatePre)
                || !TryParseVersion(current, out var currentCore, out var currentPre))
            {
                return false;
            }

            for (var i = 0; i < 3; i++)
            {
                if (candidateCore[i] != currentCore[i])
                {
                    return candidateCore[i] > currentCore[i];
                }
            }

            if (candidatePre == null && currentPre != null)
            {
                return true;
            }

            if (candidatePre != null && currentPre == null)
            {
                return false;
            }

            return string.Compare(candidatePre, currentPre, StringComparison.OrdinalIgnoreCase) > 0;
        }

        private static bool TryParseVersion(string? value, out int[] core, out string? prerelease)
        {
            core = new int[3];
            prerelease = null;
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            var text = value.Trim().TrimStart('v', 'V');
            var plus = text.IndexOf('+');
            if (plus >= 0)
            {
                text = text.Substring(0, plus);
            }

            var dash = text.IndexOf('-');
            if (dash >= 0)
            {
                prerelease = text.Substring(dash + 1);
                text = text.Substring(0, dash);
            }

            var parts = text.Split('.');
            if (parts.Length == 0 || parts.Length > 3)
            {
                return false;
            }

            for (var i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.None,
                    CultureInfo.InvariantCulture, out core[i]))
                {
                    return false;
                }
            }

            return true;
        }

        private readonly struct ReleaseAsset
        {
            public ReleaseAsset(string name, string url, long size)
            {
                Name = name;
                Url = url;
                Size = size;
            }

            public string Name { get; }
            public string Url { get; }
            public long Size { get; }
        }

        private static List<ReleaseAsset> ReadAssets(JsonElement root)
        {
            var assets = new List<ReleaseAsset>();
            if (root.TryGetProperty("assets", out var array)
                && array.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in array.EnumerateArray())
                {
                    var name = GetString(item, "name");
                    var url = GetString(item, "browser_download_url");
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(url))
                    {
                        continue;
                    }

                    var size = item.TryGetProperty("size", out var sizeElement)
                        && sizeElement.TryGetInt64(out var parsed)
                        ? parsed
                        : 0;
                    assets.Add(new ReleaseAsset(name, url, size));
                }
            }

            return assets;
        }

        private ReleaseAsset? PickAsset(List<ReleaseAsset> assets)
        {
            ReleaseAsset? firstZip = null;
            foreach (var asset in assets)
            {
                if (!asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                firstZip ??= asset;
                if (!string.IsNullOrWhiteSpace(_options.PreferredAssetFragment)
                    && asset.Name.IndexOf(_options.PreferredAssetFragment,
                        StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return asset;
                }
            }

            return firstZip;
        }

        private async Task<string?> FetchChecksumAssetAsync(
            List<ReleaseAsset> assets, string assetName, CancellationToken cancellationToken)
        {
            foreach (var asset in assets)
            {
                if (asset.Name.IndexOf("sha256", StringComparison.OrdinalIgnoreCase) < 0
                    && asset.Name.IndexOf("checksum", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }

                try
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, asset.Url);
                    request.Headers.UserAgent.ParseAdd("MMNextPOS-AutoUpdate");
                    using var response = await _client
                        .SendAsync(request, cancellationToken).ConfigureAwait(false);
                    if (!response.IsSuccessStatusCode)
                    {
                        continue;
                    }

                    var text = await response.Content
                        .ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                    var checksum = FindChecksumInText(text, assetName);
                    if (checksum != null)
                    {
                        return checksum;
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Checksum lookup is best-effort; download still works.
                }
            }

            return null;
        }

        /// <summary>
        /// Finds a SHA-256 in release notes / a SHA256SUMS file, preferring
        /// the line that names the asset ("&lt;hash&gt;  MMNextPOS-win-x64.zip").
        /// </summary>
        public static string? FindChecksumInText(string? text, string assetName)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            string? fallback = null;
            foreach (var line in text.Split('\n'))
            {
                var match = Sha256Pattern.Match(line);
                if (!match.Success)
                {
                    continue;
                }

                if (line.IndexOf(assetName, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return match.Value.ToLowerInvariant();
                }

                fallback ??= match.Value.ToLowerInvariant();
            }

            return fallback;
        }

        private static async Task<string> ComputeSha256Async(
            string path, CancellationToken cancellationToken)
        {
            using var sha = SHA256.Create();
            await using var stream = new FileStream(
                path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await sha.ComputeHashAsync(stream, cancellationToken)
                .ConfigureAwait(false);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string? GetString(JsonElement element, string property)
            => element.TryGetProperty(property, out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // Best effort; the caller already gets the real error.
            }
        }
    }
}
