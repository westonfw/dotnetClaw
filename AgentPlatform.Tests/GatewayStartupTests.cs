using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace AgentPlatform.Tests;

public class GatewayStartupTests
{
    [Fact]
    public async Task HealthEndpoint_StartsGatewaySuccessfully()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AgentsEndpoint_ReturnsRegisteredAgents()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var agents = await client.GetFromJsonAsync<List<AgentInfo>>("/api/agents");

        Assert.NotNull(agents);
        Assert.Contains(agents, agent => agent.Name == "freight-quote");
        Assert.Contains(agents, agent => agent.Name == "general");
    }

    private sealed record AgentInfo(string Name, string Description, string[] SupportedChannels, int Priority);
}
