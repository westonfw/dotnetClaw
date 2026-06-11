using AgentPlatform.Core.Agents;
using AgentPlatform.Core.Memory;
using AgentPlatform.Gateway.Models;
using AgentPlatform.Gateway.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Tests;

public class GatewayServiceTests
{
    [Fact]
    public async Task ProcessAsync_SelectsAgentAndPersistsConversation()
    {
        var registry = new AgentRegistry(NullLogger<AgentRegistry>.Instance);
        registry.Register(new StaticAgent("general"));
        var store = new InMemorySessionStore();
        var service = new GatewayService(new AgentSelector(registry, new FakeLlmClient([]), NullLogger<AgentSelector>.Instance), store, NullLogger<GatewayService>.Instance);

        var response = await service.ProcessAsync(new IncomingMessageDto("web", "s1", "u1", "hello"));
        var history = await store.GetHistoryAsync("s1");

        Assert.True(response.Success);
        Assert.Equal("general", response.Content);
        Assert.Equal(["user", "assistant"], history.Select(h => h.Role).ToArray());
    }
}
