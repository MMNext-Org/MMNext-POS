using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public class TurnstileVerificationServiceTests
    {
        private static CloudflareTurnstileVerificationService CreateService(string? secretKey)
        {
            var values = new Dictionary<string, string?>();
            if (secretKey != null)
                values["Cloudflare:Turnstile:SecretKey"] = secretKey;
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(values)
                .Build();
            return new CloudflareTurnstileVerificationService(configuration);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("YOUR_SECRET_KEY")]
        public async Task Verify_PassesWhenTurnstileNotConfigured(string? secretKey)
        {
            // Regression: placeholder keys in appsettings must not block login
            // with "Security verification failed" when no widget/token exists.
            var service = CreateService(secretKey);
            Assert.True(await service.VerifyAsync(string.Empty));
        }

        [Fact]
        public async Task Verify_FailsForEmptyTokenWhenConfigured()
        {
            var service = CreateService("real-secret-key");
            Assert.False(await service.VerifyAsync(string.Empty));
        }
    }
}
