namespace AgentPlatform.Core.Memory;

public sealed class InMemoryMemoryService : IMemoryService
{
    private readonly List<(string Id, string UserId, string Content, string? AgentName, DateTime CreatedAt)> _entries = [];

    public Task SaveAsync(string userId, string content, string? agentName = null, CancellationToken ct = default)
    {
        _entries.Add((Guid.NewGuid().ToString("N"), userId, content, agentName, DateTime.UtcNow));
        return Task.CompletedTask;
    }

    public Task<List<MemoryEntry>> SearchAsync(string userId, string query, int topK = 5, CancellationToken ct = default)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var results = _entries.Where(e => e.UserId == userId)
            .Select(e => new MemoryEntry(e.Id, e.Content, e.AgentName, e.CreatedAt, terms.Any(t => e.Content.Contains(t, StringComparison.OrdinalIgnoreCase)) ? 1f : 0.1f))
            .OrderByDescending(e => e.Similarity)
            .Take(topK)
            .ToList();
        return Task.FromResult(results);
    }

    public Task DeleteAsync(string memoryId, CancellationToken ct = default)
    {
        _entries.RemoveAll(e => e.Id == memoryId);
        return Task.CompletedTask;
    }
}
