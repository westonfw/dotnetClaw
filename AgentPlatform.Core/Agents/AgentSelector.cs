using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Models;
using Microsoft.Extensions.Logging;

namespace AgentPlatform.Core.Agents;

public class AgentSelector
{
    private readonly IAgentRegistry _registry;
    private readonly ILlmClient _llmClient;
    private readonly ILogger<AgentSelector> _logger;

    public AgentSelector(IAgentRegistry registry, ILlmClient llmClient, ILogger<AgentSelector> logger)
    {
        _registry = registry;
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<IAgent> SelectAsync(string userMessage, string channelId, string? explicitAgentName = null, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(explicitAgentName))
        {
            var explicitAgent = _registry.Get(explicitAgentName);
            if (explicitAgent is not null) return explicitAgent;
        }

        var candidates = _registry.GetForChannel(channelId);
        if (candidates.Count == 0) throw new InvalidOperationException("没有可用的 Agent");
        if (candidates.Count == 1) return candidates[0];

        var agentList = string.Join("\n", candidates.Select((a, i) => $"{i + 1}. {a.Name}：{a.Description}"));
        var prompt = $"""
            用户消息：{userMessage}

            可用的 Agent 列表：
            {agentList}

            请只回复最合适的 Agent 序号（1-{candidates.Count}），不要有其他文字。
            """;
        try
        {
            var response = await _llmClient.CompleteAsync(new LlmRequest("claude-haiku-4-5-20251001", [LlmMessage.User(prompt)], MaxTokens: 10), ct);
            if (int.TryParse(response.Text?.Trim(), out var idx) && idx >= 1 && idx <= candidates.Count)
            {
                _logger.LogDebug("AgentSelector chose {Name}", candidates[idx - 1].Name);
                return candidates[idx - 1];
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AgentSelector LLM call failed, falling back to first agent");
        }
        return candidates[0];
    }
}
