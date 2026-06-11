using AgentPlatform.Core.LLM;
using Npgsql;
using Pgvector;

namespace AgentPlatform.Core.Memory;

public class MemoryService : IMemoryService
{
    private readonly NpgsqlDataSource _db;
    private readonly IEmbeddingClient _embeddings;

    public MemoryService(NpgsqlDataSource db, IEmbeddingClient embeddings)
    {
        _db = db;
        _embeddings = embeddings;
    }

    public async Task SaveAsync(string userId, string content, string? agentName = null, CancellationToken ct = default)
    {
        var embedding = await _embeddings.EmbedAsync(content, ct);
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO agent_memories (user_id, content, agent_name, embedding, created_at)
            VALUES ($1, $2, $3, $4, NOW())
            """;
        cmd.Parameters.AddWithValue(userId);
        cmd.Parameters.AddWithValue(content);
        cmd.Parameters.AddWithValue(agentName ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue(new Vector(embedding));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<List<MemoryEntry>> SearchAsync(string userId, string query, int topK = 5, CancellationToken ct = default)
    {
        var embedding = await _embeddings.EmbedAsync(query, ct);
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id::text, content, agent_name, created_at, 1 - (embedding <=> $1) AS similarity
            FROM agent_memories
            WHERE user_id = $2
            ORDER BY embedding <=> $1
            LIMIT $3
            """;
        cmd.Parameters.AddWithValue(new Vector(embedding));
        cmd.Parameters.AddWithValue(userId);
        cmd.Parameters.AddWithValue(topK);
        var results = new List<MemoryEntry>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new MemoryEntry(
                reader.GetString(0),
                reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetDateTime(3),
                (float)reader.GetDouble(4)));
        }
        return results;
    }

    public async Task DeleteAsync(string memoryId, CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM agent_memories WHERE id = $1";
        cmd.Parameters.AddWithValue(Guid.Parse(memoryId));
        await cmd.ExecuteNonQueryAsync(ct);
    }
}
