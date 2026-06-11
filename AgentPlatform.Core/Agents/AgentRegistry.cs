using Microsoft.Extensions.Logging;

namespace AgentPlatform.Core.Agents;

public interface IAgentRegistry
{
    void Register(IAgent agent);
    IAgent? Get(string name);
    IReadOnlyList<IAgent> GetAll();
    IReadOnlyList<IAgent> GetForChannel(string channelId);
}

public class AgentRegistry : IAgentRegistry
{
    private readonly Dictionary<string, IAgent> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<AgentRegistry> _logger;

    public AgentRegistry(ILogger<AgentRegistry> logger) => _logger = logger;

    public void Register(IAgent agent)
    {
        _agents[agent.Name] = agent;
        _logger.LogInformation("Registered agent: {Name} ({Description})", agent.Name, agent.Description);
    }

    public IAgent? Get(string name) => _agents.GetValueOrDefault(name);
    public IReadOnlyList<IAgent> GetAll() => _agents.Values.OrderByDescending(a => a.Priority).ThenBy(a => a.Name).ToList();
    public IReadOnlyList<IAgent> GetForChannel(string channelId) => GetAll()
        .Where(a => a.SupportedChannels.Contains("*") || a.SupportedChannels.Contains(channelId, StringComparer.OrdinalIgnoreCase))
        .ToList();
}
