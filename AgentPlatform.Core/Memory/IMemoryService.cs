namespace AgentPlatform.Core.Memory;

public interface IMemoryService
{
    Task SaveAsync(string userId, string content, string? agentName = null, CancellationToken ct = default);
    Task<List<MemoryEntry>> SearchAsync(string userId, string query, int topK = 5, CancellationToken ct = default);
    Task DeleteAsync(string memoryId, CancellationToken ct = default);
}

public record MemoryEntry(string Id, string Content, string? AgentName, DateTime CreatedAt, float Similarity);
