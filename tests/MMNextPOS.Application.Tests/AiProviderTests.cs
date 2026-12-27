using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class AiProviderTests
    {
        private sealed class MemorySecretStore : ISecretStore
        {
            private readonly Dictionary<string, string> _values = new();
            public string? GetSecret(string name)
                => _values.TryGetValue(name, out var v) ? v : null;
            public void SetSecret(string name, string? value)
            {
                if (value == null) _values.Remove(name);
                else _values[name] = value;
            }
        }

        private sealed class FakeHandler : HttpMessageHandler
        {
            private readonly string _json;
            private readonly HttpStatusCode _status;
            public HttpRequestMessage? LastRequest { get; private set; }
            public string? LastBody { get; private set; }

            public FakeHandler(string json, HttpStatusCode status = HttpStatusCode.OK)
            {
                _json = json;
                _status = status;
            }

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                LastRequest = request;
                LastBody = request.Content == null
                    ? null
                    : await request.Content.ReadAsStringAsync(cancellationToken);
                return new HttpResponseMessage(_status)
                {
                    Content = new StringContent(_json)
                };
            }
        }

        [Fact]
        public async Task Gemini_NoKeyConfigured_IsUnavailableAndReturnsNull()
        {
            var provider = new GeminiAiProvider(new MemorySecretStore(),
                new HttpClient(new FakeHandler("{}")));

            Assert.False(provider.IsAvailable);
            Assert.Null(await provider.ExplainAsync("hello"));
        }

        [Fact]
        public async Task Gemini_WithOwnerKey_SendsKeyHeaderAndParsesText()
        {
            var secrets = new MemorySecretStore();
            secrets.SetSecret(AiSecretNames.GeminiApiKey, "test-key-not-real");
            var handler = new FakeHandler(
                """{"candidates":[{"content":{"parts":[{"text":"အဖြေ"}]}}]}""");
            var provider = new GeminiAiProvider(secrets, new HttpClient(handler));

            var result = await provider.ExplainAsync("ရှင်းပြပါ");

            Assert.True(provider.IsAvailable);
            Assert.Equal("အဖြေ", result);
            Assert.Equal("test-key-not-real",
                string.Join(",", handler.LastRequest!.Headers.GetValues("x-goog-api-key")));
            Assert.Contains("generativelanguage.googleapis.com",
                handler.LastRequest.RequestUri!.ToString());
        }

        [Fact]
        public async Task OpenAi_WithOwnerKey_SendsBearerAndParsesText()
        {
            var secrets = new MemorySecretStore();
            secrets.SetSecret(AiSecretNames.OpenAiApiKey, "test-key-not-real");
            var handler = new FakeHandler(
                """{"choices":[{"message":{"content":"answer"}}]}""");
            var provider = new OpenAiProvider(secrets, new HttpClient(handler));

            var result = await provider.ExplainAsync("explain");

            Assert.Equal("answer", result);
            Assert.Equal("Bearer", handler.LastRequest!.Headers.Authorization!.Scheme);
            Assert.Contains("api.openai.com", handler.LastRequest.RequestUri!.ToString());
        }

        [Fact]
        public async Task Provider_HttpError_ReturnsNullForTemplateFallback()
        {
            var secrets = new MemorySecretStore();
            secrets.SetSecret(AiSecretNames.OpenAiApiKey, "test-key-not-real");
            var provider = new OpenAiProvider(secrets,
                new HttpClient(new FakeHandler("{}", HttpStatusCode.Unauthorized)));

            Assert.Null(await provider.ExplainAsync("explain"));
        }
    }
}
