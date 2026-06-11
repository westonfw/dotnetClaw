using AgentPlatform.Core.Agents;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using StackExchange.Redis;

namespace AgentPlatform.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgentPlatformCore(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient(nameof(AnthropicLlmClient));
        services.AddSingleton<ILlmClient>(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(AnthropicLlmClient));
            var key = configuration["Anthropic:ApiKey"] ?? configuration["ANTHROPIC__APIKEY"] ?? "missing-api-key";
            var logger = sp.GetRequiredService<ILogger<AnthropicLlmClient>>();
            return new AnthropicLlmClient(http, key, logger);
        });
        services.AddSingleton<IEmbeddingClient, DeterministicEmbeddingClient>();
        services.AddSingleton<IAgentRegistry, AgentRegistry>();
        services.AddSingleton<IToolRegistry, ToolRegistry>();
        services.AddSingleton<AgentSelector>();

        var redisConnection = configuration["Redis:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(redisConnection))
        {
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisConnection));
            services.AddSingleton<ISessionStore, RedisSessionStore>();
        }
        else services.AddSingleton<ISessionStore, InMemorySessionStore>();

        var dbConnection = configuration["Database:ConnectionString"];
        if (!string.IsNullOrWhiteSpace(dbConnection))
        {
            services.AddSingleton(_ => NpgsqlDataSource.Create(dbConnection));
            services.AddSingleton<IMemoryService, MemoryService>();
        }
        else services.AddSingleton<IMemoryService, InMemoryMemoryService>();

        return services;
    }

    public static IServiceCollection AddAgent<TAgent>(this IServiceCollection services) where TAgent : class, IAgent
    {
        services.AddSingleton<TAgent>();
        services.AddHostedService<AgentRegistrationService<TAgent>>();
        return services;
    }

    public static IServiceCollection AddTool<TTool>(this IServiceCollection services) where TTool : class, ITool
    {
        services.AddSingleton<TTool>();
        services.AddHostedService<ToolRegistrationService<TTool>>();
        return services;
    }
}

public sealed class AgentRegistrationService<TAgent> : IHostedService where TAgent : class, IAgent
{
    private readonly IAgentRegistry _registry;
    private readonly TAgent _agent;
    public AgentRegistrationService(IAgentRegistry registry, TAgent agent) { _registry = registry; _agent = agent; }
    public Task StartAsync(CancellationToken cancellationToken) { _registry.Register(_agent); return Task.CompletedTask; }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class ToolRegistrationService<TTool> : IHostedService where TTool : class, ITool
{
    private readonly IToolRegistry _registry;
    private readonly TTool _tool;
    public ToolRegistrationService(IToolRegistry registry, TTool tool) { _registry = registry; _tool = tool; }
    public Task StartAsync(CancellationToken cancellationToken) { _registry.Register(_tool); return Task.CompletedTask; }
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
