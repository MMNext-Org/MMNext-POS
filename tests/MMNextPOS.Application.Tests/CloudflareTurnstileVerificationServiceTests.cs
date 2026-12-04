using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class CloudflareTurnstileVerificationServiceTests
    {
        private static readonly Uri VerificationEndpoint = new("https://api.example.test/security/turnstile/verify");

        [Fact]
        public async Task VerifyAsync_Success_PostsOnlyTheResponseTokenToConfiguredBackend()
        {
            Uri? requestUri = null;
            HttpMethod? requestMethod = null;
            string? requestBody = null;
            using var client = CreateClient(async (request, _) =>
            {
                requestUri = request.RequestUri;
                requestMethod = request.Method;
                requestBody = await request.Content!.ReadAsStringAsync();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json")
                };
            });
            var service = CreateService(client);

            var result = await service.VerifyAsync("widget-response-token");

            Assert.True(result);
            Assert.Equal(VerificationEndpoint, requestUri);
            Assert.Equal(HttpMethod.Post, requestMethod);
            using var payload = JsonDocument.Parse(requestBody!);
            Assert.Equal("widget-response-token", payload.RootElement.GetProperty("response").GetString());
            Assert.False(payload.RootElement.TryGetProperty("secret", out _));
            Assert.DoesNotContain("secret", requestBody!, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public async Task VerifyAsync_BackendRejectsToken_ReturnsFalse()
        {
            using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"success\":false}", Encoding.UTF8, "application/json")
            }));

            var result = await CreateService(client).VerifyAsync("invalid-token");

            Assert.False(result);
        }

        [Fact]
        public async Task VerifyAsync_NonSuccessHttpStatus_ReturnsFalse()
        {
            using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));

            var result = await CreateService(client).VerifyAsync("widget-response-token");

            Assert.False(result);
        }

        [Fact]
        public async Task VerifyAsync_MalformedBackendResponse_ReturnsFalse()
        {
            using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-json", Encoding.UTF8, "application/json")
            }));

            var result = await CreateService(client).VerifyAsync("widget-response-token");

            Assert.False(result);
        }

        [Fact]
        public async Task VerifyAsync_UnavailableBackend_ReturnsFalse()
        {
            using var client = CreateClient((_, _) => throw new HttpRequestException("backend unavailable"));

            var result = await CreateService(client).VerifyAsync("widget-response-token");

            Assert.False(result);
        }

        [Fact]
        public async Task VerifyAsync_BlankOrOversizedToken_ReturnsFalseWithoutRequest()
        {
            var requestCount = 0;
            using var client = CreateClient((_, _) =>
            {
                requestCount++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json")
                });
            });
            var service = CreateService(client);

            Assert.False(await service.VerifyAsync("  "));
            Assert.False(await service.VerifyAsync(new string('x', 2049)));
            Assert.Equal(0, requestCount);
        }

        [Theory]
        [InlineData(false, "https://api.example.test/verify")]
        [InlineData(true, "http://api.example.test/verify")]
        [InlineData(true, "not-an-absolute-url")]
        public async Task VerifyAsync_DisabledOrInsecureConfiguration_ReturnsFalseWithoutRequest(
            bool enabled,
            string endpoint)
        {
            var requestCount = 0;
            using var client = CreateClient((_, _) =>
            {
                requestCount++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"success\":true}", Encoding.UTF8, "application/json")
                });
            });
            var service = CreateService(client, enabled, endpoint);

            Assert.False(await service.VerifyAsync("widget-response-token"));
            Assert.Equal(0, requestCount);
        }

        private static CloudflareTurnstileVerificationService CreateService(
            HttpClient client,
            bool enabled = true,
            string? endpoint = null)
        {
            return new CloudflareTurnstileVerificationService(
                Options.Create(new CloudflareTurnstileOptions
                {
                    Enabled = enabled,
                    SiteKey = "public-test-site-key",
                    VerificationEndpoint = endpoint ?? VerificationEndpoint.ToString()
                }),
                client);
        }

        private static HttpClient CreateClient(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        {
            return new HttpClient(new StubHttpMessageHandler(handler));
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;

            public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
            {
                _handler = handler;
            }

            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                return _handler(request, cancellationToken);
            }
        }
    }
}
