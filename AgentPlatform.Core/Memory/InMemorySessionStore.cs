using AgentPlatform.Core.Models;

namespace AgentPlatform.Core.Memory;

public sealed class InMemorySessionStore : ISessionStore
{
    private readonly Dictionary<string, Session> _sessions = new();
    private readonly Dictionary<string, List<LlmMessage>> _messages = new();

    public Task<Session> GetOrCreateAsync(string sessionId, string userId, string channelId, CancellationToken ct = default)
    {
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            session = new Session(sessionId, userId, channelId, DateTime.UtcNow);
            _sessions[sessionId] = session;
        }
        return Task.FromResult(session);
    }

    public Task AppendMessageAsync(string sessionId, LlmMessage message, CancellationToken ct = default)
    {
        if (!_messages.TryGetValue(sessionId, out var list)) _messages[sessionId] = list = [];
        list.Add(message);
        return Task.CompletedTask;
    }

    public Task<List<LlmMessage>> GetHistoryAsync(string sessionId, int maxMessages = 50, CancellationToken ct = default)
        => Task.FromResult(_messages.GetValueOrDefault(sessionId, []).TakeLast(maxMessages).ToList());

    public Task<IReadOnlyList<Session>> ListAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<Session>>(_sessions.Values.OrderByDescending(s => s.CreatedAt).ToList());

    public Task ClearAsync(string sessionId, CancellationToken ct = default)
    {
        _messages.Remove(sessionId);
        _sessions.Remove(sessionId);
        return Task.CompletedTask;
    }
}
