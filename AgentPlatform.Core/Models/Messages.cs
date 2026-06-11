using System.Text.Json.Serialization;

namespace AgentPlatform.Core.Models;

public record IncomingMessage(
    string ChannelId,
    string SessionId,
    string UserId,
    MessageContent Content,
    Dictionary<string, object>? Metadata = null);

public record OutgoingMessage(
    string SessionId,
    MessageContent Content,
    MessageType Type = MessageType.Text);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "$type")]
[JsonDerivedType(typeof(TextContent), "text")]
[JsonDerivedType(typeof(AttachmentContent), "attachment")]
public abstract record MessageContent;

public record TextContent(string Text) : MessageContent;
public record AttachmentContent(string Url, string MimeType, string? FileName) : MessageContent;

public enum MessageType { Text, Markdown, File, Error }

public record LlmMessage(string Role, object Content)
{
    public static LlmMessage User(string text) => new("user", text);
    public static LlmMessage Assistant(string text) => new("assistant", text);
    public static LlmMessage ToolResult(string toolUseId, string result) =>
        new("user", new[]
        {
            new { type = "tool_result", tool_use_id = toolUseId, content = result }
        });
}
