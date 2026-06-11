using AgentPlatform.Agents;
using AgentPlatform.Core.Agents;
using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging.Abstractions;

namespace AgentPlatform.Tests;

public class FreightQuoteAgentTests
{
    [Fact]
    public async Task FreightQuoteAgent_InjectsUserMemoriesBeforeLlmCall()
    {
        var memory = new InMemoryMemoryService();
        await memory.SaveAsync("u1", "上海到洛杉矶历史报价 1200 USD", "freight-quote");
        var tools = new ToolRegistry(NullLogger<ToolRegistry>.Instance);
        var llm = new FakeLlmClient([new LlmResponse("end_turn", "报价已分析", null)]);
        var agent = new FreightQuoteAgent(llm, tools, memory, NullLogger<FreightQuoteAgent>.Instance);

        var response = await agent.RunAsync(new AgentContext("s1", "u1", "web", "上海 洛杉矶 报价", []));

        Assert.True(response.Success);
        Assert.Contains(llm.Requests[0].Messages, m => m.Content.ToString()!.Contains("历史报价"));
    }
}
