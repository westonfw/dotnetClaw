using AgentPlatform.Core.Models;

namespace AgentPlatform.Core.Memory;

public interface ISessionStore
{
    Task<Session> GetOrCreateAsync(string sessionId, string userId, string channelId, CancellationToken ct = default);
    Task AppendMessageAsync(string sessionId, LlmMessage message, CancellationToken ct = default);
    Task<List<LlmMessage>> GetHistoryAsync(string sessionId, int maxMessages = 50, CancellationToken ct = default);
    Task<IReadOnlyList<Session>> ListAsync(CancellationToken ct = default);
    Task ClearAsync(string sessionId, CancellationToken ct = default);
}

public record Session(string Id, string UserId, string ChannelId, DateTime CreatedAt, string? ActiveAgentName = null);
