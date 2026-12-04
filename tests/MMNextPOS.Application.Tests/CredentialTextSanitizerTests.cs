using MMNextPOS.Application.Services;
using Xunit;

namespace MMNextPOS.Application.Tests
{
    public sealed class CredentialTextSanitizerTests
    {
        [Theory]
        [InlineData("Authorization: Bearer credential-ending-in-period.", "Authorization: Bearer [REDACTED]")]
        [InlineData("Authorization: Bearer credential-ending-in-period.. Retry.", "Authorization: Bearer [REDACTED] Retry.")]
        [InlineData("Authorization: Bearer token...., retry safely", "Authorization: Bearer [REDACTED], retry safely")]
        [InlineData("Authorization: Bearer token...) retry safely", "Authorization: Bearer [REDACTED]) retry safely")]
        [InlineData("Authorization: Bearer token...] retry safely", "Authorization: Bearer [REDACTED]] retry safely")]
        [InlineData("Authorization: Bearer token...! retry safely", "Authorization: Bearer [REDACTED]! retry safely")]
        [InlineData("Authorization: Bearer token...\" retry safely", "Authorization: Bearer [REDACTED]\" retry safely")]
        [InlineData("Authorization: Bearer token...' retry safely", "Authorization: Bearer [REDACTED]' retry safely")]
        [InlineData("Authorization: Bearer value. next diagnostic", "Authorization: Bearer [REDACTED] next diagnostic")]
        [InlineData("X-API-Key: credential-ending-in-period.", "X-API-Key: [REDACTED]")]
        [InlineData("X-API-Key: credential-ending-in-period.. Retry.", "X-API-Key: [REDACTED] Retry.")]
        [InlineData("X-API-Key: token....; retry safely", "X-API-Key: [REDACTED]; retry safely")]
        [InlineData("X-API-Key: token...) retry safely", "X-API-Key: [REDACTED]) retry safely")]
        [InlineData("X-API-Key: token...] retry safely", "X-API-Key: [REDACTED]] retry safely")]
        [InlineData("X-API-Key: token...! retry safely", "X-API-Key: [REDACTED]! retry safely")]
        [InlineData("X-API-Key: token...\" retry safely", "X-API-Key: [REDACTED]\" retry safely")]
        [InlineData("X-API-Key: token...' retry safely", "X-API-Key: [REDACTED]' retry safely")]
        [InlineData("X-API-Key: value. next diagnostic", "X-API-Key: [REDACTED] next diagnostic")]
        public void Sanitize_RedactsTerminalPeriodsAndPreservesSeparatedDiagnosticText(
            string text,
            string expected)
        {
            Assert.Equal(expected, CredentialTextSanitizer.Sanitize(text));
        }

        [Theory]
        [InlineData("Password: \"quoted-password\"; Retry safely", "Password: [REDACTED]; Retry safely")]
        [InlineData("API Key: 'quoted-api-key', retry safely", "API Key: [REDACTED], retry safely")]
        [InlineData("Token: \"quoted-token\" next diagnostic", "Token: [REDACTED] next diagnostic")]
        public void Sanitize_RedactsColonDelimitedCredentialValuesAndPreservesSeparatedDiagnosticText(
            string text,
            string expected)
        {
            Assert.Equal(expected, CredentialTextSanitizer.Sanitize(text));
        }

        [Theory]
        [InlineData("Credential: credential-secret", "Credential: [REDACTED]")]
        [InlineData("Credentials=credentials-secret", "Credentials=[REDACTED]")]
        [InlineData("refresh_token=refresh-secret", "refresh_token=[REDACTED]")]
        [InlineData("id-token: id-secret", "id-token: [REDACTED]")]
        [InlineData("OAuth Token = oauth-secret", "OAuth Token = [REDACTED]")]
        [InlineData("Session Token: session-secret", "Session Token: [REDACTED]")]
        public void Sanitize_RedactsCredentialAndOAuthTokenAssignmentVariants(string text, string expected)
        {
            Assert.Equal(expected, CredentialTextSanitizer.Sanitize(text));
        }

        [Theory]
        [InlineData("Secret=part1,part2", "Secret=[REDACTED]")]
        [InlineData("Password=part1, part2", "Password=[REDACTED]")]
        [InlineData("Password=part1, part2; retry safely", "Password=[REDACTED]")]
        [InlineData("Password=part1;part2", "Password=[REDACTED]")]
        [InlineData("Password=part1;part2; retry safely", "Password=[REDACTED]")]
        [InlineData("Password=part1, part2 and adjacent diagnostic; context retained", "Password=[REDACTED]")]
        [InlineData("Secret=unquoted-secret, continue safely", "Secret=[REDACTED]")]
        [InlineData("ApiKey=unquoted-api-secret, continue safely", "ApiKey=[REDACTED]")]
        [InlineData("Secret=unquoted-secret, continue safely; route retained", "Secret=[REDACTED]")]
        [InlineData("Server=db.internal;User ID=app;Password=part1;Database=app", "Server=db.internal;User ID=[REDACTED]")]
        [InlineData("Password=part1;part2\nClearly separated next line", "Password=[REDACTED]")]
        [InlineData("Password=part1\npart2;still-secret\nretry safely", "Password=[REDACTED]")]
        [InlineData("Password=part1\r\npart2;still-secret\r\nretry safely", "Password=[REDACTED]")]
        [InlineData("Password=\"line1\nline2\"\nRetry safely", "Password=[REDACTED]\nRetry safely")]
        [InlineData("Password='line1\nline2'\nRetry safely", "Password=[REDACTED]\nRetry safely")]
        [InlineData("Secret={line1\nline2}\nRetry safely", "Secret=[REDACTED]")]
        [InlineData("Password=\"line1\nline2\nRetry safely", "Password=[REDACTED]")]
        [InlineData("Secret={line1\nline2\nRetry safely", "Secret=[REDACTED]")]
        [InlineData("Password={part1}part2}", "Password=[REDACTED]")]
        [InlineData("Password={{part1}part2}\nRetry safely", "Password=[REDACTED]")]
        [InlineData("Password={part1\\}part2}\nRetry safely", "Password=[REDACTED]")]
        [InlineData("Password=\"part1\"part2\nRetry safely", "Password=[REDACTED]")]
        [InlineData("Password=\"line1\nline2 \"\"quoted\"\" tail\"\nRetry safely", "Password=[REDACTED]\nRetry safely")]
        public void Sanitize_RedactsAmbiguousCredentialValuesThroughDiagnosticEnd(
            string text,
            string expected)
        {
            Assert.Equal(expected, CredentialTextSanitizer.Sanitize(text));
        }

        [Fact]
        public void Sanitize_RedactsRemainderWhenDoubleQuoteIsBackslashEscaped()
        {
            var text = "Password=\"part1\\" + "\"part2\"\nRetry safely";

            Assert.Equal("Password=[REDACTED]", CredentialTextSanitizer.Sanitize(text));
        }

        [Fact]
        public void Sanitize_RedactsRemainderWhenSingleQuoteIsBackslashEscaped()
        {
            var text = "Password='part1\\" + "'part2'\nRetry safely";

            Assert.Equal("Password=[REDACTED]", CredentialTextSanitizer.Sanitize(text));
        }

        [Theory]
        [InlineData("Request failed\nCookie: session=session-secret; refresh=refresh-secret\nRetry safely", "Request failed\nCookie: [REDACTED]\nRetry safely")]
        [InlineData("Set-Cookie: session=session-secret; Path=/; HttpOnly; Secure\nNext diagnostic", "Set-Cookie: [REDACTED]\nNext diagnostic")]
        [InlineData("Cookie: not-configured\nNext diagnostic", "Cookie: not-configured\nNext diagnostic")]
        public void Sanitize_RedactsCookieHeadersWithoutConsumingFollowingDiagnosticLines(
            string text,
            string expected)
        {
            Assert.Equal(expected, CredentialTextSanitizer.Sanitize(text));
        }
    }
}
