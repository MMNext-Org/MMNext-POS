using System.Threading;
using System.Threading.Tasks;

namespace MMNextPOS.Application.Services
{
    /// <summary>
    /// Optional AI layer. The POS core must work fully offline without any
    /// provider configured; AI only adds explanations/insights on top of
    /// numbers computed by deterministic services. Implementations may wrap
    /// NVIDIA/OpenAI/Gemini/local models behind this interface. Never send
    /// tenant data to a provider without tenant consent.
    /// </summary>
    public interface IAiProvider
    {
        bool IsAvailable { get; }

        /// <summary>Explain already-computed figures in plain language. Must not invent numbers.</summary>
        Task<string?> ExplainAsync(string prompt, CancellationToken cancellationToken = default);
    }

    /// <summary>Default provider: AI disabled, everything still works.</summary>
    public sealed class NullAiProvider : IAiProvider
    {
        public bool IsAvailable => false;

        public Task<string?> ExplainAsync(string prompt, CancellationToken cancellationToken = default)
            => Task.FromResult<string?>(null);
    }
}
