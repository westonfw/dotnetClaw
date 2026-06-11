using AgentPlatform.Core.Models;

namespace AgentPlatform.Core.Agents;

public interface IAgent
{
    string Name { get; }
    string Description { get; }
    string[] SupportedChannels { get; }
    int Priority { get; }
    Task<AgentResponse> RunAsync(AgentContext context, CancellationToken ct = default);
}

public record AgentContext(
    string SessionId,
    string UserId,
    string ChannelId,
    string UserMessage,
    List<LlmMessage> History,
    Dictionary<string, object>? UserMeta = null);

public record AgentResponse(
    bool Success,
    string Content,
    AgentResponseType Type = AgentResponseType.Text,
    string? Error = null,
    Dictionary<string, object>? Metadata = null);

public enum AgentResponseType { Text, Markdown, Json, Error }
