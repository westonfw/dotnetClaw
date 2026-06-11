using System.Net.Http.Json;
using System.Text.Json;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Configuration;

namespace AgentPlatform.Tools;

public class WebSearchTool : ITool
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    public string Name => "web_search";
    public ToolDefinition Definition => new(Name, "搜索互联网，返回前 5 条相关结果的标题、摘要和 URL", new
    {
        type = "object",
        properties = new { query = new { type = "string" } },
        required = new[] { "query" }
    });

    public WebSearchTool(HttpClient http, IConfiguration config)
    {
        _http = http;
        _apiKey = config["Tools:WebSearch:ApiKey"] ?? "missing-api-key";
    }

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var query = input.GetProperty("query").GetString()!;
        if (_apiKey == "missing-api-key") return new ToolResult(false, "缺少 Brave Search API Key", "MissingApiKey");
        var url = $"https://api.search.brave.com/res/v1/web/search?q={Uri.EscapeDataString(query)}&count=5";
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("Accept", "application/json");
        req.Headers.Add("X-Subscription-Token", _apiKey);
        var res = await _http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();
        var json = await res.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
        var results = json.GetProperty("web").GetProperty("results").EnumerateArray().Select(r => new
        {
            title = r.GetProperty("title").GetString(),
            description = r.GetProperty("description").GetString(),
            url = r.GetProperty("url").GetString()
        });
        return new ToolResult(true, JsonSerializer.Serialize(results));
    }
}
