using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Built-in AI provider kinds the shop owner can connect with their own
    /// account/API key (BYOK). "Login" here means the owner pastes their own
    /// Gemini or OpenAI API key in Settings; neither provider offers a
    /// consumer OAuth flow for third-party desktop apps, so BYOK is the
    /// supported path. Keys never leave the device except to the chosen
    /// provider's own API, and are stored via <see cref="ISecretStore"/>
    /// (DPAPI-encrypted on Windows), never in appsettings or the database
    /// in plain text, and never sent to MMNext cloud.
    /// </summary>
    public enum AiProviderKind
    {
        None,
        Gemini,
        OpenAi
    }

    /// <summary>
    /// Secure per-device secret storage. The WinForms host implements this
    /// with Windows DPAPI (CurrentUser scope); tests use an in-memory fake.
    /// </summary>
    public interface ISecretStore
    {
        string? GetSecret(string name);
        void SetSecret(string name, string? value);
    }

    public static class AiSecretNames
    {
        public const string GeminiApiKey = "ai.gemini.apiKey";
        public const string OpenAiApiKey = "ai.openai.apiKey";
        public const string ProviderKind = "ai.provider.kind";
    }

    /// <summary>
    /// Shared HTTP plumbing for BYOK providers. The key is resolved per call
    /// from the secret store so rotating/removing it in Settings takes
    /// effect immediately. Any failure returns null: the assistant falls
    /// back to its Burmese template answer and the POS keeps working.
    /// </summary>
    public abstract class HttpAiProviderBase : IAiProvider
    {
        private readonly ISecretStore _secrets;
        private readonly HttpClient _client;

        protected HttpAiProviderBase(ISecretStore secrets, HttpClient? client = null)
        {
            _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
            _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        }

        protected abstract string SecretName { get; }
        protected abstract HttpRequestMessage BuildRequest(string apiKey, string prompt);
        protected abstract string? ParseResponse(string json);

        public bool IsAvailable => !string.IsNullOrWhiteSpace(_secrets.GetSecret(SecretName));

        public async Task<string?> ExplainAsync(string prompt, CancellationToken cancellationToken = default)
        {
            var apiKey = _secrets.GetSecret(SecretName);
            if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(prompt))
                return null;
            try
            {
                using var request = BuildRequest(apiKey.Trim(), prompt);
                using var response = await _client.SendAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return null;
                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                var text = ParseResponse(json);
                return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
            }
            catch
            {
                // Offline / provider down / bad key: template fallback wins.
                return null;
            }
        }

        protected static StringContent JsonBody(object body)
            => new(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
    }

    /// <summary>Google Gemini (generativelanguage API), owner's own key.</summary>
    public sealed class GeminiAiProvider : HttpAiProviderBase
    {
        public const string DefaultModel = "gemini-2.5-flash";
        private readonly string _model;

        public GeminiAiProvider(ISecretStore secrets, HttpClient? client = null, string model = DefaultModel)
            : base(secrets, client)
        {
            _model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        }

        protected override string SecretName => AiSecretNames.GeminiApiKey;

        protected override HttpRequestMessage BuildRequest(string apiKey, string prompt)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent");
            request.Headers.Add("x-goog-api-key", apiKey);
            request.Content = JsonBody(new
            {
                contents = new[] { new { parts = new[] { new { text = prompt } } } }
            });
            return request;
        }

        protected override string? ParseResponse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("candidates", out var candidates)
                || candidates.GetArrayLength() == 0)
                return null;
            var parts = candidates[0].GetProperty("content").GetProperty("parts");
            return parts.GetArrayLength() == 0 ? null : parts[0].GetProperty("text").GetString();
        }
    }

    /// <summary>OpenAI ChatGPT (chat completions API), owner's own key.</summary>
    public sealed class OpenAiProvider : HttpAiProviderBase
    {
        public const string DefaultModel = "gpt-4o-mini";
        private readonly string _model;

        public OpenAiProvider(ISecretStore secrets, HttpClient? client = null, string model = DefaultModel)
            : base(secrets, client)
        {
            _model = string.IsNullOrWhiteSpace(model) ? DefaultModel : model.Trim();
        }

        protected override string SecretName => AiSecretNames.OpenAiApiKey;

        protected override HttpRequestMessage BuildRequest(string apiKey, string prompt)
        {
            var request = new HttpRequestMessage(
                HttpMethod.Post, "https://api.openai.com/v1/chat/completions");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            request.Content = JsonBody(new
            {
                model = _model,
                messages = new[] { new { role = "user", content = prompt } }
            });
            return request;
        }

        protected override string? ParseResponse(string json)
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("choices", out var choices)
                || choices.GetArrayLength() == 0)
                return null;
            return choices[0].GetProperty("message").GetProperty("content").GetString();
        }
    }
}
