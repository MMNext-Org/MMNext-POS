using System;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Client-visible settings for the Turnstile widget and its server-side verification API.
    /// Never place a Turnstile secret key in this client configuration.
    /// </summary>
    public sealed class CloudflareTurnstileOptions
    {
        public const string SectionName = "Cloudflare:Turnstile";

        /// <summary>
        /// Explicit opt-in. Keep false until a server-side verifier has been deployed and configured.
        /// </summary>
        public bool Enabled { get; set; }

        /// <summary>
        /// Public Turnstile site key, safe to include in a desktop client.
        /// </summary>
        public string SiteKey { get; set; } = string.Empty;

        /// <summary>
        /// HTTPS endpoint on a separately deployed backend that verifies the token with Cloudflare.
        /// </summary>
        public string VerificationEndpoint { get; set; } = string.Empty;

        public bool HasSecureVerificationEndpoint =>
            Uri.TryCreate(VerificationEndpoint, UriKind.Absolute, out var endpoint) &&
            string.Equals(endpoint.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(endpoint.Host) &&
            string.IsNullOrEmpty(endpoint.UserInfo);

        public bool IsReady =>
            Enabled &&
            !string.IsNullOrWhiteSpace(SiteKey) &&
            HasSecureVerificationEndpoint;
    }
}
