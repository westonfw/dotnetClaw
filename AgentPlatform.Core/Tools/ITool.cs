using System.Text.Json;
using AgentPlatform.Core.Models;

namespace AgentPlatform.Core.Tools;

public interface ITool
{
    string Name { get; }
    ToolDefinition Definition { get; }
    Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default);
}

public interface IToolRegistry
{
    void Register(ITool tool);
    ITool? Get(string name);
    IReadOnlyList<ITool> GetAll();
}
