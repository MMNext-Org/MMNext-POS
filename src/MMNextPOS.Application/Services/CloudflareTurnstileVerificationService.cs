using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Client for a separately hosted API that performs Cloudflare Turnstile Siteverify.
    /// The desktop application sends only the widget response token; the secret stays on the backend.
    /// </summary>
    public sealed class CloudflareTurnstileVerificationService : ITurnstileVerificationService
    {
        private static readonly HttpClient SharedHttpClient = new(new HttpClientHandler
        {
            AllowAutoRedirect = false
        })
        {
            Timeout = TimeSpan.FromSeconds(10)
        };

        private readonly CloudflareTurnstileOptions _options;
        private readonly HttpClient _httpClient;

        public CloudflareTurnstileVerificationService(IOptions<CloudflareTurnstileOptions> options)
            : this(options, SharedHttpClient)
        {
        }

        public CloudflareTurnstileVerificationService(
            IOptions<CloudflareTurnstileOptions> options,
            HttpClient httpClient)
        {
            ArgumentNullException.ThrowIfNull(options);
            _options = options.Value;
            _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        }

        public async Task<bool> VerifyAsync(string token)
        {
            if (!_options.IsReady || string.IsNullOrWhiteSpace(token) || token.Length > 2048)
            {
                return false;
            }

            var content = new StringContent(
                JsonSerializer.Serialize(new { response = token }),
                Encoding.UTF8,
                "application/json");

            using (content)
            {
                try
                {
                    using var response = await _httpClient
                        .PostAsync(_options.VerificationEndpoint, content)
                        .ConfigureAwait(false);

                    if (!response.IsSuccessStatusCode)
                    {
                        return false;
                    }

                    var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                    var result = JsonSerializer.Deserialize<TurnstileVerificationResult>(json);
                    return result?.Success ?? false;
                }
                catch (Exception exception) when (
                    exception is HttpRequestException or TaskCanceledException or JsonException)
                {
                    return false;
                }
            }
        }

        private sealed class TurnstileVerificationResult
        {
            [JsonPropertyName("success")]
            public bool Success { get; set; }
        }
    }
}
