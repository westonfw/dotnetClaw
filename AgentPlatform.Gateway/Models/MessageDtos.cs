using AgentPlatform.Core.Models;

namespace AgentPlatform.Gateway.Models;

public record IncomingMessageDto(
    string ChannelId,
    string SessionId,
    string UserId,
    string Content,
    Dictionary<string, object>? Metadata = null,
    string? AgentName = null)
{
    public IncomingMessage ToDomain() => new(ChannelId, SessionId, UserId, new TextContent(Content), Metadata);
}

public record OutgoingMessageDto(string SessionId, string Content, string Type, bool Success = true, string? Error = null);
public record AgentInfoDto(string Name, string Description, string[] SupportedChannels, int Priority);
public record ToolInfoDto(string Name, string Description, object InputSchema);
public record SessionInfoDto(string Id, string UserId, string ChannelId, DateTime CreatedAt, string? ActiveAgentName);
public record LlmMessageDto(string Role, object Content);
