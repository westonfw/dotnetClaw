using System.Text.Json;
using AgentPlatform.Core.Models;
using StackExchange.Redis;

namespace AgentPlatform.Core.Memory;

public class RedisSessionStore : ISessionStore
{
    private static readonly TimeSpan SessionTtl = TimeSpan.FromDays(7);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly IConnectionMultiplexer _redis;

    public RedisSessionStore(IConnectionMultiplexer redis) => _redis = redis;

    public async Task<Session> GetOrCreateAsync(string sessionId, string userId, string channelId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}:meta";
        var json = await db.StringGetAsync(key);
        if (json.HasValue) return JsonSerializer.Deserialize<Session>((string)json!, JsonOptions)!;
        var session = new Session(sessionId, userId, channelId, DateTime.UtcNow);
        await db.StringSetAsync(key, JsonSerializer.Serialize(session, JsonOptions), SessionTtl);
        await db.SetAddAsync("sessions:index", sessionId);
        return session;
    }

    public async Task AppendMessageAsync(string sessionId, LlmMessage message, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}:messages";
        await db.ListRightPushAsync(key, JsonSerializer.Serialize(message, JsonOptions));
        await db.KeyExpireAsync(key, SessionTtl);
    }

    public async Task<List<LlmMessage>> GetHistoryAsync(string sessionId, int maxMessages = 50, CancellationToken ct = default)
    {
        var entries = await _redis.GetDatabase().ListRangeAsync($"session:{sessionId}:messages", -maxMessages, -1);
        return entries.Select(e => JsonSerializer.Deserialize<LlmMessage>((string)e!, JsonOptions)!).ToList();
    }

    public async Task<IReadOnlyList<Session>> ListAsync(CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        var ids = await db.SetMembersAsync("sessions:index");
        var sessions = new List<Session>();
        foreach (var id in ids)
        {
            var json = await db.StringGetAsync($"session:{id}:meta");
            if (json.HasValue) sessions.Add(JsonSerializer.Deserialize<Session>((string)json!, JsonOptions)!);
        }
        return sessions.OrderByDescending(s => s.CreatedAt).ToList();
    }

    public async Task ClearAsync(string sessionId, CancellationToken ct = default)
    {
        var db = _redis.GetDatabase();
        await db.KeyDeleteAsync($"session:{sessionId}:messages");
        await db.KeyDeleteAsync($"session:{sessionId}:meta");
        await db.SetRemoveAsync("sessions:index", sessionId);
    }
}
