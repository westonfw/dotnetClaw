using System.Net;
using System.Text;
using System.Text.Json;
using AgentPlatform.Core.Tools;
using AgentPlatform.Tools;
using Microsoft.Extensions.Configuration;

namespace AgentPlatform.Tests.ToolTests;

public class ToolBehaviorTests
{
    [Fact]
    public async Task FileSystemTool_RejectsPathTraversal()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Tools:FileSystem:BasePath"] = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))
        }).Build();
        var tool = new FileSystemTool(config);

        var result = await tool.ExecuteAsync(JsonDocument.Parse("{\"action\":\"read\",\"path\":\"../secret.txt\"}").RootElement);

        Assert.False(result.Success);
        Assert.Equal("SecurityError", result.Error);
    }

    [Fact]
    public async Task HttpRequestTool_ReturnsErrorForNonSuccessStatus()
    {
        var tool = new HttpRequestTool(new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("bad", Encoding.UTF8, "text/plain")
        })));

        var result = await tool.ExecuteAsync(JsonDocument.Parse("{\"url\":\"https://example.test\",\"method\":\"GET\"}").RootElement);

        Assert.False(result.Success);
        Assert.Equal("bad", result.Content);
        Assert.Equal("HTTP 400", result.Error);
    }

    [Fact]
    public async Task DatabaseQueryTool_RejectsNonSelectSqlBeforeOpeningConnection()
    {
        var tool = new DatabaseQueryTool(null!);

        var result = await tool.ExecuteAsync(JsonDocument.Parse("{\"sql\":\"DELETE FROM users\"}").RootElement);

        Assert.False(result.Success);
        Assert.Equal("SecurityError", result.Error);
    }
}
