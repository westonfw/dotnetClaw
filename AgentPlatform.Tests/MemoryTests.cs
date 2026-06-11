using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Models;

namespace AgentPlatform.Tests;

public class MemoryTests
{
    [Fact]
    public async Task InMemorySessionStore_AppendsAndReturnsRecentHistory()
    {
        var store = new InMemorySessionStore();
        await store.GetOrCreateAsync("s1", "u1", "web");
        await store.AppendMessageAsync("s1", LlmMessage.User("first"));
        await store.AppendMessageAsync("s1", LlmMessage.Assistant("second"));

        var history = await store.GetHistoryAsync("s1", maxMessages: 1);
        var sessions = await store.ListAsync();

        Assert.Single(history);
        Assert.Equal("assistant", history[0].Role);
        Assert.Single(sessions);
        Assert.Equal("s1", sessions[0].Id);
    }

    [Fact]
    public async Task InMemoryMemoryService_SearchesUserScopedMemories()
    {
        var service = new InMemoryMemoryService();
        await service.SaveAsync("u1", "Shanghai port quote is 120 USD", "freight");
        await service.SaveAsync("u2", "Other user memory", "freight");

        var results = await service.SearchAsync("u1", "Shanghai quote");

        Assert.Single(results);
        Assert.Contains("Shanghai", results[0].Content);
        Assert.Equal("freight", results[0].AgentName);
    }
}
