using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AgentPlatform.Core.Models;
using Microsoft.Extensions.Logging;

namespace AgentPlatform.Core.LLM;

public class AnthropicLlmClient : ILlmClient
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly ILogger<AnthropicLlmClient> _logger;
    private readonly Uri _messagesEndpoint;

    public string ProviderName => "anthropic";

    public AnthropicLlmClient(HttpClient http, string apiKey, ILogger<AnthropicLlmClient> logger, string? baseUrl = null)
    {
        _http = http;
        _apiKey = apiKey;
        _logger = logger;
        _messagesEndpoint = new Uri((baseUrl ?? "https://api.anthropic.com").TrimEnd('/') + "/v1/messages");
    }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        using var req = BuildHttpRequest(request, stream: false);
        _logger.LogDebug("Calling Anthropic API, model={Model}, tools={ToolCount}", request.Model, request.Tools?.Count ?? 0);
        var res = await _http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        return ParseResponse(json);
    }

    public async IAsyncEnumerable<string> StreamAsync(LlmRequest request, [EnumeratorCancellation] CancellationToken ct = default)
    {
        using var req = BuildHttpRequest(request, stream: true);
        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();
        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);
        while (!ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null) yield break;
            if (line?.StartsWith("data: ", StringComparison.Ordinal) != true) continue;
            var data = line[6..];
            if (data == "[DONE]") yield break;
            var chunk = JsonSerializer.Deserialize<JsonElement>(data);
            var text = ExtractStreamDelta(chunk);
            if (text is not null) yield return text;
        }
    }

    private HttpRequestMessage BuildHttpRequest(LlmRequest request, bool stream)
    {
        var req = new HttpRequestMessage(HttpMethod.Post, _messagesEndpoint);
        req.Headers.Add("x-api-key", _apiKey);
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Content = JsonContent.Create(BuildRequestBody(request, stream));
        return req;
    }

    private static object BuildRequestBody(LlmRequest req, bool stream)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = req.Model,
            ["max_tokens"] = req.MaxTokens,
            ["temperature"] = req.Temperature,
            ["messages"] = req.Messages.Select(m => new { role = m.Role, content = m.Content }).ToArray()
        };
        if (!string.IsNullOrWhiteSpace(req.SystemPrompt)) body["system"] = req.SystemPrompt;
        if (req.Tools?.Count > 0)
        {
            body["tools"] = req.Tools.Select(t => new
            {
                name = t.Name,
                description = t.Description,
                input_schema = t.InputSchema
            }).ToArray();
        }
        if (stream) body["stream"] = true;
        return body;
    }

    private static LlmResponse ParseResponse(JsonElement json)
    {
        var stopReason = json.GetProperty("stop_reason").GetString() ?? "end_turn";
        string? text = null;
        List<ToolCall>? toolCalls = null;
        foreach (var block in json.GetProperty("content").EnumerateArray())
        {
            var type = block.GetProperty("type").GetString();
            if (type == "text") text = string.Concat(text, block.GetProperty("text").GetString());
            if (type == "tool_use")
            {
                toolCalls ??= [];
                toolCalls.Add(new ToolCall(
                    block.GetProperty("id").GetString()!,
                    block.GetProperty("name").GetString()!,
                    block.GetProperty("input").Clone()));
            }
        }
        return new LlmResponse(stopReason, text, toolCalls);
    }

    private static string? ExtractStreamDelta(JsonElement chunk)
    {
        if (chunk.TryGetProperty("delta", out var delta) && delta.TryGetProperty("text", out var text))
            return text.GetString();
        return null;
    }
}
