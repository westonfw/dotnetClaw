using System.Text.Json;
using AgentPlatform.Core.Agents;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Tests;

public class AgentCoreTests
{
    [Fact]
    public void AgentRegistry_ReturnsAgentsByPriorityAndChannel()
    {
        var registry = new AgentRegistry(NullLogger<AgentRegistry>.Instance);
        registry.Register(new StaticAgent("general", priority: 1));
        registry.Register(new StaticAgent("telegram", ["telegram"], priority: 5));

        Assert.Equal(["telegram", "general"], registry.GetForChannel("telegram").Select(a => a.Name));
        Assert.Equal(["general"], registry.GetForChannel("web").Select(a => a.Name));
    }

    [Fact]
    public async Task AgentSelector_UsesExplicitNameBeforeLlm()
    {
        var registry = new AgentRegistry(NullLogger<AgentRegistry>.Instance);
        registry.Register(new StaticAgent("freight"));
        registry.Register(new StaticAgent("general"));
        var selector = new AgentSelector(registry, new FakeLlmClient([]), NullLogger<AgentSelector>.Instance);

        var selected = await selector.SelectAsync("hello", "web", "freight");

        Assert.Equal("freight", selected.Name);
    }

    [Fact]
    public async Task BaseAgent_ExecutesToolAndReturnsFinalLlmResponse()
    {
        var registry = new ToolRegistry(NullLogger<ToolRegistry>.Instance);
        registry.Register(new EchoTool());
        var llm = new FakeLlmClient([
            new LlmResponse("tool_use", null, [new ToolCall("call_1", "echo", JsonDocument.Parse("{\"text\":\"ping\"}").RootElement.Clone())]),
            new LlmResponse("end_turn", "pong", null)
        ]);
        var agent = new ToolAgent(llm, registry);

        var result = await agent.RunAsync(new AgentContext("s1", "u1", "web", "hi", []));

        Assert.True(result.Success);
        Assert.Equal("pong", result.Content);
        Assert.Contains(llm.Requests[1].Messages, m => m.Role == "user" && JsonSerializer.Serialize(m.Content).Contains("ping"));
    }
}
