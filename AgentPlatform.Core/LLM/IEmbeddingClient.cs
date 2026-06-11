namespace AgentPlatform.Core.LLM;

public interface IEmbeddingClient
{
    Task<float[]> EmbedAsync(string input, CancellationToken ct = default);
}

public sealed class DeterministicEmbeddingClient : IEmbeddingClient
{
    public Task<float[]> EmbedAsync(string input, CancellationToken ct = default)
    {
        var vector = new float[1536];
        for (var i = 0; i < input.Length; i++)
            vector[i % vector.Length] += input[i] / 255f;
        return Task.FromResult(vector);
    }
}
