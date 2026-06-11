using System.Net;
using AgentPlatform.Core.Agents;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Tests;

public sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(handler(request));
}

public sealed class FakeLlmClient : ILlmClient
{
    private readonly Queue<LlmResponse> _responses;
    public List<LlmRequest> Requests { get; } = [];
    public string ProviderName => "fake";

    public FakeLlmClient(IEnumerable<LlmResponse> responses) => _responses = new Queue<LlmResponse>(responses);

    public Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        Requests.Add(request);
        return Task.FromResult(_responses.Count > 0 ? _responses.Dequeue() : new LlmResponse("end_turn", "", null));
    }

    public async IAsyncEnumerable<string> StreamAsync(LlmRequest request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var response = await CompleteAsync(request, ct);
        if (!string.IsNullOrEmpty(response.Text)) yield return response.Text;
    }
}

public sealed class StaticAgent(string name, string[]? channels = null, int priority = 0) : IAgent
{
    public string Name { get; } = name;
    public string Description => $"{Name} agent";
    public string[] SupportedChannels { get; } = channels ?? ["*"];
    public int Priority { get; } = priority;
    public Task<AgentResponse> RunAsync(AgentContext context, CancellationToken ct = default) => Task.FromResult(new AgentResponse(true, Name));
}

public sealed class EchoTool : ITool
{
    public string Name => "echo";
    public ToolDefinition Definition => new(Name, "Echo input", new { type = "object" });
    public Task<ToolResult> ExecuteAsync(System.Text.Json.JsonElement input, CancellationToken ct = default)
        => Task.FromResult(new ToolResult(true, input.GetProperty("text").GetString()!));
}

public sealed class ToolAgent(ILlmClient llm, IToolRegistry tools)
    : BaseAgent(llm, tools, NullLogger<ToolAgent>.Instance)
{
    public override string Name => "tool-agent";
    public override string Description => "tool test";
    protected override string SystemPrompt => "Use tools";
    protected override IEnumerable<string> RequiredTools => ["echo"];
}
