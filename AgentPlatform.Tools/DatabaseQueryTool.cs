using System.Text.Json;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Npgsql;

namespace AgentPlatform.Tools;

public class DatabaseQueryTool : ITool
{
    private readonly NpgsqlDataSource _db;
    public string Name => "database_query";
    public ToolDefinition Definition => new(Name, "执行 PostgreSQL 只读 SQL 查询，返回 JSON 格式结果", new
    {
        type = "object",
        properties = new { sql = new { type = "string", description = "SELECT 语句" }, parameters = new { type = "array", description = "参数列表（可选）" } },
        required = new[] { "sql" }
    });

    public DatabaseQueryTool(NpgsqlDataSource db) => _db = db;

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var sql = input.GetProperty("sql").GetString()!;
        if (!sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            return new ToolResult(false, "只允许 SELECT 查询", "SecurityError");
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return new ToolResult(true, JsonSerializer.Serialize(rows));
    }
}
