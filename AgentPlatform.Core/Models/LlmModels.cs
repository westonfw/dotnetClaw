using System.Text.Json;

namespace AgentPlatform.Core.Models;

public record LlmRequest(
    string Model,
    List<LlmMessage> Messages,
    List<ToolDefinition>? Tools = null,
    string? SystemPrompt = null,
    int MaxTokens = 4096,
    float Temperature = 0.7f);

public record LlmResponse(
    string StopReason,
    string? Text,
    List<ToolCall>? ToolCalls);

public record ToolDefinition(
    string Name,
    string Description,
    object InputSchema);

public record ToolCall(
    string Id,
    string Name,
    JsonElement Input);

public record ToolResult(
    bool Success,
    string Content,
    string? Error = null);
