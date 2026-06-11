using Microsoft.Extensions.Logging;

namespace AgentPlatform.Core.Tools;

public class ToolRegistry : IToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<ToolRegistry> _logger;

    public ToolRegistry(ILogger<ToolRegistry> logger) => _logger = logger;

    public void Register(ITool tool)
    {
        _tools[tool.Name] = tool;
        _logger.LogInformation("Registered tool: {Name}", tool.Name);
    }

    public ITool? Get(string name) => _tools.GetValueOrDefault(name);
    public IReadOnlyList<ITool> GetAll() => _tools.Values.OrderBy(t => t.Name).ToList();
}
