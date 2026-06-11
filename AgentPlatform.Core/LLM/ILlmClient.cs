using AgentPlatform.Core.Models;

namespace AgentPlatform.Core.LLM;

public interface ILlmClient
{
    string ProviderName { get; }
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default);
    IAsyncEnumerable<string> StreamAsync(LlmRequest request, CancellationToken ct = default);
}
