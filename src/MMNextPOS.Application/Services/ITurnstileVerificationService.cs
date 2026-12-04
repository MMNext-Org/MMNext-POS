using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Client-side abstraction for asking a separately hosted backend to validate a Turnstile token.
    /// The desktop application must never receive or use the Turnstile secret key.
    /// </summary>
    public interface ITurnstileVerificationService
    {
        /// <summary>
        /// Requests validation of a Cloudflare Turnstile token from the configured HTTPS backend.
        /// </summary>
        /// <param name="token">The Turnstile response token from the client.</param>
        /// <returns>True only if the backend reports a successful verification.</returns>
        Task<bool> VerifyAsync(string token);
    }
}
