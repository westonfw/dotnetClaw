using System.Net;
using System.Text;
using System.Text.Json;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Tests;

public class AnthropicLlmClientTests
{
    [Fact]
    public async Task CompleteAsync_SendsAnthropicToolRequestAndParsesToolUse()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(req =>
        {
            captured = req;
            capturedBody = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            var responseJson = """
            {
              "stop_reason": "tool_use",
              "content": [
                { "type": "text", "text": "checking" },
                { "type": "tool_use", "id": "toolu_1", "name": "web_search", "input": { "query": "ports" } }
              ]
            }
            """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json")
            };
        });
        var client = new AnthropicLlmClient(new HttpClient(handler), "test-key", NullLogger<AnthropicLlmClient>.Instance);

        var response = await client.CompleteAsync(new LlmRequest(
            Model: "claude-test",
            Messages: [LlmMessage.User("hello")],
            Tools: [new ToolDefinition("web_search", "Search", new { type = "object" })],
            SystemPrompt: "system"));

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("test-key", captured.Headers.GetValues("x-api-key").Single());
        using var json = JsonDocument.Parse(capturedBody!);
        Assert.Equal("claude-test", json.RootElement.GetProperty("model").GetString());
        Assert.Equal("system", json.RootElement.GetProperty("system").GetString());
        Assert.Equal("web_search", json.RootElement.GetProperty("tools")[0].GetProperty("name").GetString());
        Assert.Equal("tool_use", response.StopReason);
        Assert.Equal("checking", response.Text);
        Assert.Equal("web_search", response.ToolCalls!.Single().Name);
    }
}
