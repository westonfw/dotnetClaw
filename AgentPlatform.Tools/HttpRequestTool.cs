using System.Text;
using System.Text.Json;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;

namespace AgentPlatform.Tools;

public class HttpRequestTool : ITool
{
    private readonly HttpClient _http;
    public string Name => "http_request";
    public ToolDefinition Definition => new(Name, "发起 HTTP 请求（GET/POST/PUT/DELETE），返回响应内容", new
    {
        type = "object",
        properties = new
        {
            url = new { type = "string", description = "请求地址" },
            method = new { type = "string", @enum = new[] { "GET", "POST", "PUT", "DELETE" } },
            headers = new { type = "object", description = "请求头（可选）" },
            body = new { type = "string", description = "请求体（可选）" }
        },
        required = new[] { "url", "method" }
    });

    public HttpRequestTool(HttpClient http) => _http = http;

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var url = input.GetProperty("url").GetString()!;
        var method = input.GetProperty("method").GetString()!;
        using var req = new HttpRequestMessage(new HttpMethod(method), url);
        if (input.TryGetProperty("headers", out var headers))
        {
            foreach (var h in headers.EnumerateObject())
                req.Headers.TryAddWithoutValidation(h.Name, h.Value.GetString());
        }
        if (input.TryGetProperty("body", out var body))
            req.Content = new StringContent(body.GetString() ?? string.Empty, Encoding.UTF8, "application/json");
        var res = await _http.SendAsync(req, ct);
        var content = await res.Content.ReadAsStringAsync(ct);
        return new ToolResult(res.IsSuccessStatusCode, content, res.IsSuccessStatusCode ? null : $"HTTP {(int)res.StatusCode}");
    }
}
