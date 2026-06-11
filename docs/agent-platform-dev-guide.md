# Agent 平台开发指引

> 本文档供 Codex 顺序执行，每个 Phase 完成后再进入下一个。
> 技术栈：.NET 10 (C#) 后端 + TypeScript 前端/SDK + PostgreSQL + Redis

---

## 目录

- [架构总览](#架构总览)
- [Phase 1：项目骨架与 LLM 核心](#phase-1项目骨架与-llm-核心)
- [Phase 2：Agent 平台核心](#phase-2agent-平台核心)
- [Phase 3：Tool 工具系统](#phase-3tool-工具系统)
- [Phase 4：会话与记忆系统](#phase-4会话与记忆系统)
- [Phase 5：渠道接入层](#phase-5渠道接入层)
- [Phase 6：Web 管理界面](#phase-6web-管理界面)
- [Phase 7：内置业务 Agent 示例](#phase-7内置业务-agent-示例)
- [数据库 Schema](#数据库-schema)
- [环境变量参考](#环境变量参考)
- [目录结构](#目录结构)

---

## 架构总览

```
┌──────────────────────────────────────────────────────┐
│                   渠道接入层 (TypeScript)              │
│   Web · CLI · Telegram · 飞书 · 微信 · REST API       │
└─────────────────────┬────────────────────────────────┘
                      │ 统一 IncomingMessage
┌─────────────────────▼────────────────────────────────┐
│              Gateway 网关层 (.NET Core)                │
│      会话管理 · 渠道路由 · 认证 · 限流                │
└─────────────────────┬────────────────────────────────┘
                      │
┌─────────────────────▼────────────────────────────────┐
│             Agent 调度层 (.NET Core)                   │
│      AgentRegistry · AgentSelector · TaskQueue        │
└──────┬──────────────┬──────────────┬─────────────────┘
       │              │              │
  ┌────▼────┐   ┌─────▼───┐   ┌─────▼───┐
  │ Agent A │   │ Agent B │   │ Agent C │  ← 插件化，动态注册
  └────┬────┘   └─────┬───┘   └─────┬───┘
       └──────────────┴──────────────┘
                      │ Tool calls
┌─────────────────────▼────────────────────────────────┐
│              Tool Registry (.NET Core)                │
│    HTTP · 文件 · 数据库 · 代码执行 · MCP 协议         │
└─────────────────────┬────────────────────────────────┘
                      │
┌─────────────────────▼────────────────────────────────┐
│                  基础设施层                            │
│       PostgreSQL · Redis · pgvector · MinIO           │
└──────────────────────────────────────────────────────┘
```

**核心设计原则：**
- Agent 和 Tool 均为插件，通过注册表动态加载，互不依赖
- 所有渠道统一转换为 `IncomingMessage`，Agent 无需感知渠道类型
- LLM 调用通过统一 Client 抽象，支持切换 Claude / OpenAI 兼容 / 国内模型
- 每个 Agent 内部运行标准的 Tool Calling 循环，平台提供基类

---

## Phase 1：项目骨架与 LLM 核心

> 目标：跑通一个最简单的 Tool Calling 循环，CLI 输入输出。

### 1.1 创建解决方案结构

```bash
mkdir AgentPlatform && cd AgentPlatform

# .NET 解决方案
dotnet new sln -n AgentPlatform
dotnet new webapi -n AgentPlatform.Gateway       --framework net10.0
dotnet new classlib -n AgentPlatform.Core        --framework net10.0
dotnet new classlib -n AgentPlatform.Agents      --framework net10.0
dotnet new classlib -n AgentPlatform.Tools       --framework net10.0
dotnet new classlib -n AgentPlatform.Channels    --framework net10.0
dotnet new xunit -n AgentPlatform.Tests          --framework net10.0

dotnet sln add AgentPlatform.Gateway
dotnet sln add AgentPlatform.Core
dotnet sln add AgentPlatform.Agents
dotnet sln add AgentPlatform.Tools
dotnet sln add AgentPlatform.Channels
dotnet sln add AgentPlatform.Tests

# 项目引用
dotnet add AgentPlatform.Gateway reference AgentPlatform.Core
dotnet add AgentPlatform.Agents reference AgentPlatform.Core
dotnet add AgentPlatform.Tools reference AgentPlatform.Core
dotnet add AgentPlatform.Channels reference AgentPlatform.Core
dotnet add AgentPlatform.Gateway reference AgentPlatform.Agents
dotnet add AgentPlatform.Gateway reference AgentPlatform.Tools
dotnet add AgentPlatform.Gateway reference AgentPlatform.Channels

# TypeScript 工作区
mkdir -p clients/sdk clients/web-ui clients/cli
cd clients && npm init -w sdk -w web-ui -w cli
```

### 1.2 NuGet 依赖

在 `AgentPlatform.Core` 安装：

```bash
dotnet add AgentPlatform.Core package Microsoft.Extensions.DependencyInjection.Abstractions
dotnet add AgentPlatform.Core package Microsoft.Extensions.Logging.Abstractions
dotnet add AgentPlatform.Core package System.Text.Json

dotnet add AgentPlatform.Gateway package Microsoft.AspNetCore.OpenApi
dotnet add AgentPlatform.Gateway package StackExchange.Redis
dotnet add AgentPlatform.Gateway package Npgsql.EntityFrameworkCore.PostgreSQL
dotnet add AgentPlatform.Gateway package Pgvector.EntityFrameworkCore
dotnet add AgentPlatform.Gateway package Serilog.AspNetCore
dotnet add AgentPlatform.Gateway package OpenTelemetry.Extensions.Hosting
```

### 1.3 核心类型定义

文件：`AgentPlatform.Core/Models/Messages.cs`

```csharp
namespace AgentPlatform.Core.Models;

/// <summary>从任意渠道进入系统的统一消息格式</summary>
public record IncomingMessage(
    string ChannelId,       // "web" | "telegram" | "feishu" | "api" | "cli"
    string SessionId,
    string UserId,
    MessageContent Content,
    Dictionary<string, object>? Metadata = null
);

public record OutgoingMessage(
    string SessionId,
    MessageContent Content,
    MessageType Type = MessageType.Text
);

public abstract record MessageContent;
public record TextContent(string Text) : MessageContent;
public record AttachmentContent(string Url, string MimeType, string? FileName) : MessageContent;

public enum MessageType { Text, Markdown, File, Error }

/// <summary>LLM 对话消息</summary>
public record LlmMessage(string Role, object Content)  // Role: "user"|"assistant"|"tool"
{
    public static LlmMessage User(string text) => new("user", text);
    public static LlmMessage Assistant(string text) => new("assistant", text);
    public static LlmMessage ToolResult(string toolUseId, string result) =>
        new("user", new[]
        {
            new { type = "tool_result", tool_use_id = toolUseId, content = result }
        });
}
```

文件：`AgentPlatform.Core/Models/LlmModels.cs`

```csharp
namespace AgentPlatform.Core.Models;

public record LlmRequest(
    string Model,
    List<LlmMessage> Messages,
    List<ToolDefinition>? Tools = null,
    string? SystemPrompt = null,
    int MaxTokens = 4096,
    float Temperature = 0.7f
);

public record LlmResponse(
    string StopReason,          // "end_turn" | "tool_use" | "max_tokens"
    string? Text,
    List<ToolCall>? ToolCalls
);

public record ToolDefinition(
    string Name,
    string Description,
    object InputSchema             // JSON Schema object
);

public record ToolCall(
    string Id,
    string Name,
    System.Text.Json.JsonElement Input
);

public record ToolResult(
    bool Success,
    string Content,
    string? Error = null
);
```

### 1.4 LLM Client 抽象

文件：`AgentPlatform.Core/LLM/ILlmClient.cs`

```csharp
namespace AgentPlatform.Core.LLM;

public interface ILlmClient
{
    string ProviderName { get; }
    Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default);
    IAsyncEnumerable<string> StreamAsync(LlmRequest request, CancellationToken ct = default);
}
```

文件：`AgentPlatform.Core/LLM/AnthropicLlmClient.cs`

```csharp
namespace AgentPlatform.Core.LLM;

/// <summary>
/// 直接调用 Anthropic API，兼容 OpenAI 格式的模型只需继承此类改 BaseUrl
/// </summary>
public class AnthropicLlmClient : ILlmClient
{
    private readonly HttpClient _http;
    private readonly string _apiKey;
    private readonly ILogger<AnthropicLlmClient> _logger;

    public string ProviderName => "anthropic";

    public AnthropicLlmClient(HttpClient http, string apiKey, ILogger<AnthropicLlmClient> logger)
    {
        _http = http;
        _apiKey = apiKey;
        _logger = logger;
    }

    public async Task<LlmResponse> CompleteAsync(LlmRequest request, CancellationToken ct = default)
    {
        var body = BuildRequestBody(request);

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages");
        req.Headers.Add("x-api-key", _apiKey);
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Content = JsonContent.Create(body);

        _logger.LogDebug("Calling Anthropic API, model={Model}, tools={ToolCount}",
            request.Model, request.Tools?.Count ?? 0);

        var res = await _http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();

        var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
        return ParseResponse(json);
    }

    public async IAsyncEnumerable<string> StreamAsync(LlmRequest request,
        [EnumeratorCancellation] CancellationToken ct = default)
    {
        var body = BuildRequestBody(request, stream: true);
        // SSE 流式实现
        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api.anthropic.com/v1/messages");
        req.Headers.Add("x-api-key", _apiKey);
        req.Headers.Add("anthropic-version", "2023-06-01");
        req.Content = JsonContent.Create(body);

        using var res = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        res.EnsureSuccessStatusCode();

        await using var stream = await res.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream && !ct.IsCancellationRequested)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line?.StartsWith("data: ") == true)
            {
                var data = line[6..];
                if (data == "[DONE]") yield break;
                var chunk = JsonSerializer.Deserialize<JsonElement>(data);
                var text = ExtractStreamDelta(chunk);
                if (text != null) yield return text;
            }
        }
    }

    private static object BuildRequestBody(LlmRequest req, bool stream = false)
    {
        var body = new Dictionary<string, object>
        {
            ["model"] = req.Model,
            ["max_tokens"] = req.MaxTokens,
            ["messages"] = req.Messages.Select(m => new { role = m.Role, content = m.Content }),
        };
        if (req.SystemPrompt != null) body["system"] = req.SystemPrompt;
        if (req.Tools?.Count > 0)
            body["tools"] = req.Tools.Select(t => new
            {
                name = t.Name,
                description = t.Description,
                input_schema = t.InputSchema
            });
        if (stream) body["stream"] = true;
        return body;
    }

    private static LlmResponse ParseResponse(JsonElement json)
    {
        var stopReason = json.GetProperty("stop_reason").GetString()!;
        string? text = null;
        List<ToolCall>? toolCalls = null;

        foreach (var block in json.GetProperty("content").EnumerateArray())
        {
            var type = block.GetProperty("type").GetString();
            if (type == "text")
                text = block.GetProperty("text").GetString();
            else if (type == "tool_use")
            {
                toolCalls ??= new();
                toolCalls.Add(new ToolCall(
                    block.GetProperty("id").GetString()!,
                    block.GetProperty("name").GetString()!,
                    block.GetProperty("input")
                ));
            }
        }
        return new LlmResponse(stopReason, text, toolCalls);
    }

    private static string? ExtractStreamDelta(JsonElement chunk)
    {
        if (chunk.TryGetProperty("delta", out var delta) &&
            delta.TryGetProperty("text", out var text))
            return text.GetString();
        return null;
    }
}
```

> **注意**：如需接入 DeepSeek / 阿里云百炼 / 豆包等兼容 OpenAI 格式的模型，创建 `OpenAiCompatibleLlmClient`，只需修改 `BaseUrl` 和 `Authorization` header 即可复用同一逻辑。

### 1.5 验收标准 Phase 1

- [ ] `dotnet build` 全项目无错误
- [ ] 单元测试：`AnthropicLlmClient` 能发出正确格式的 HTTP 请求（用 mock HttpClient）
- [ ] CLI 能输入一句话，调用真实 API，返回文本响应

---

## Phase 2：Agent 平台核心

> 目标：实现 AgentRegistry + BaseAgent + Tool Calling 循环，可注册和运行多个 Agent。

### 2.1 Agent 接口与基类

文件：`AgentPlatform.Core/Agents/IAgent.cs`

```csharp
namespace AgentPlatform.Core.Agents;

public interface IAgent
{
    string Name { get; }
    string Description { get; }          // 供 AgentSelector 判断何时路由到此 Agent
    string[] SupportedChannels { get; }  // ["*"] 表示所有渠道
    int Priority { get; }                // 数字越大优先级越高

    Task<AgentResponse> RunAsync(AgentContext context, CancellationToken ct = default);
}

public record AgentContext(
    string SessionId,
    string UserId,
    string ChannelId,
    string UserMessage,
    List<LlmMessage> History,
    Dictionary<string, object>? UserMeta = null
);

public record AgentResponse(
    bool Success,
    string Content,
    AgentResponseType Type = AgentResponseType.Text,
    string? Error = null,
    Dictionary<string, object>? Metadata = null
);

public enum AgentResponseType { Text, Markdown, Json, Error }
```

文件：`AgentPlatform.Core/Agents/BaseAgent.cs`

```csharp
namespace AgentPlatform.Core.Agents;

/// <summary>
/// 所有 Agent 的基类，封装标准 Tool Calling 循环。
/// 子类只需声明：SystemPrompt、使用的 Tools，以及可选的前/后处理钩子。
/// </summary>
public abstract class BaseAgent : IAgent
{
    protected readonly ILlmClient LlmClient;
    protected readonly IToolRegistry ToolRegistry;
    protected readonly ILogger Logger;

    public abstract string Name { get; }
    public abstract string Description { get; }
    public virtual string[] SupportedChannels => ["*"];
    public virtual int Priority => 0;
    public virtual string Model => "claude-sonnet-4-20250514";
    public virtual int MaxIterations => 10;    // 防止无限循环

    protected abstract string SystemPrompt { get; }

    /// <summary>子类声明自己需要的工具名称，基类从 ToolRegistry 查找</summary>
    protected virtual IEnumerable<string> RequiredTools => [];

    protected BaseAgent(ILlmClient llmClient, IToolRegistry toolRegistry, ILogger logger)
    {
        LlmClient = llmClient;
        ToolRegistry = toolRegistry;
        Logger = logger;
    }

    public async Task<AgentResponse> RunAsync(AgentContext context, CancellationToken ct = default)
    {
        Logger.LogInformation("Agent {Name} starting for session {SessionId}", Name, context.SessionId);

        var tools = RequiredTools
            .Select(n => ToolRegistry.Get(n))
            .Where(t => t != null)
            .Select(t => t!.Definition)
            .ToList();

        var messages = new List<LlmMessage>(context.History)
        {
            LlmMessage.User(context.UserMessage)
        };

        // 预处理钩子
        await OnBeforeRunAsync(context, messages, ct);

        var iterations = 0;

        while (iterations++ < MaxIterations)
        {
            var request = new LlmRequest(
                Model: Model,
                Messages: messages,
                Tools: tools.Count > 0 ? tools : null,
                SystemPrompt: SystemPrompt,
                MaxTokens: 4096
            );

            LlmResponse response;
            try
            {
                response = await LlmClient.CompleteAsync(request, ct);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "LLM call failed in agent {Name}", Name);
                return new AgentResponse(false, "LLM 调用失败，请稍后重试", AgentResponseType.Error, ex.Message);
            }

            // 把 assistant 消息加入历史
            if (response.Text != null)
                messages.Add(LlmMessage.Assistant(response.Text));

            // 完成
            if (response.StopReason == "end_turn")
            {
                var result = new AgentResponse(true, response.Text ?? string.Empty);
                await OnAfterRunAsync(context, result, ct);
                return result;
            }

            // 工具调用
            if (response.StopReason == "tool_use" && response.ToolCalls?.Count > 0)
            {
                foreach (var toolCall in response.ToolCalls)
                {
                    Logger.LogDebug("Executing tool {ToolName} (id={Id})", toolCall.Name, toolCall.Id);

                    var toolResult = await ExecuteToolAsync(toolCall, context, ct);
                    messages.Add(LlmMessage.ToolResult(toolCall.Id, toolResult.Content));

                    if (!toolResult.Success)
                        Logger.LogWarning("Tool {ToolName} failed: {Error}", toolCall.Name, toolResult.Error);
                }
                continue;
            }

            // 超出 token 或其他原因
            Logger.LogWarning("Agent {Name} loop ended unexpectedly: stop_reason={Reason}",
                Name, response.StopReason);
            break;
        }

        return new AgentResponse(false, "达到最大迭代次数，任务未完成", AgentResponseType.Error);
    }

    private async Task<ToolResult> ExecuteToolAsync(ToolCall toolCall, AgentContext context, CancellationToken ct)
    {
        var tool = ToolRegistry.Get(toolCall.Name);
        if (tool == null)
            return new ToolResult(false, $"工具 {toolCall.Name} 未注册", "ToolNotFound");

        try
        {
            return await tool.ExecuteAsync(toolCall.Input, ct);
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Tool execution error: {ToolName}", toolCall.Name);
            return new ToolResult(false, $"工具执行异常：{ex.Message}", ex.GetType().Name);
        }
    }

    /// <summary>子类可重写，在循环开始前注入额外上下文</summary>
    protected virtual Task OnBeforeRunAsync(AgentContext context, List<LlmMessage> messages, CancellationToken ct)
        => Task.CompletedTask;

    /// <summary>子类可重写，在得到最终结果后做后处理（如保存到数据库）</summary>
    protected virtual Task OnAfterRunAsync(AgentContext context, AgentResponse response, CancellationToken ct)
        => Task.CompletedTask;
}
```

### 2.2 AgentRegistry 与 AgentSelector

文件：`AgentPlatform.Core/Agents/AgentRegistry.cs`

```csharp
namespace AgentPlatform.Core.Agents;

public interface IAgentRegistry
{
    void Register(IAgent agent);
    IAgent? Get(string name);
    IReadOnlyList<IAgent> GetAll();
    IReadOnlyList<IAgent> GetForChannel(string channelId);
}

public class AgentRegistry : IAgentRegistry
{
    private readonly Dictionary<string, IAgent> _agents = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<AgentRegistry> _logger;

    public AgentRegistry(ILogger<AgentRegistry> logger) => _logger = logger;

    public void Register(IAgent agent)
    {
        _agents[agent.Name] = agent;
        _logger.LogInformation("Registered agent: {Name} ({Description})", agent.Name, agent.Description);
    }

    public IAgent? Get(string name) => _agents.GetValueOrDefault(name);

    public IReadOnlyList<IAgent> GetAll() => _agents.Values.OrderByDescending(a => a.Priority).ToList();

    public IReadOnlyList<IAgent> GetForChannel(string channelId) =>
        GetAll().Where(a => a.SupportedChannels.Contains("*") ||
                             a.SupportedChannels.Contains(channelId)).ToList();
}
```

文件：`AgentPlatform.Core/Agents/AgentSelector.cs`

```csharp
namespace AgentPlatform.Core.Agents;

/// <summary>
/// 根据消息内容和已注册的 Agent，选出最合适的 Agent。
/// 策略：优先精确匹配（用户指定 @AgentName），其次让 LLM 根据描述判断，最后 fallback 到默认 Agent。
/// </summary>
public class AgentSelector
{
    private readonly IAgentRegistry _registry;
    private readonly ILlmClient _llmClient;
    private readonly ILogger<AgentSelector> _logger;

    public AgentSelector(IAgentRegistry registry, ILlmClient llmClient, ILogger<AgentSelector> logger)
    {
        _registry = registry;
        _llmClient = llmClient;
        _logger = logger;
    }

    public async Task<IAgent> SelectAsync(string userMessage, string channelId,
        string? explicitAgentName = null, CancellationToken ct = default)
    {
        // 1. 用户显式指定
        if (explicitAgentName != null)
        {
            var explicit_ = _registry.Get(explicitAgentName);
            if (explicit_ != null) return explicit_;
        }

        var candidates = _registry.GetForChannel(channelId);
        if (candidates.Count == 0)
            throw new InvalidOperationException("没有可用的 Agent");

        // 2. 只有一个 Agent，直接返回
        if (candidates.Count == 1) return candidates[0];

        // 3. 让 LLM 根据 Agent 描述选择
        var agentList = string.Join("\n", candidates.Select((a, i) => $"{i + 1}. {a.Name}：{a.Description}"));
        var prompt = $"""
            用户消息：{userMessage}

            可用的 Agent 列表：
            {agentList}

            请只回复最合适的 Agent 序号（1-{candidates.Count}），不要有其他文字。
            """;

        try
        {
            var response = await _llmClient.CompleteAsync(new LlmRequest(
                Model: "claude-haiku-4-5-20251001",  // 选择用轻量模型降低延迟
                Messages: [LlmMessage.User(prompt)],
                MaxTokens: 10
            ), ct);

            if (int.TryParse(response.Text?.Trim(), out var idx) &&
                idx >= 1 && idx <= candidates.Count)
            {
                _logger.LogDebug("AgentSelector chose {Name}", candidates[idx - 1].Name);
                return candidates[idx - 1];
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "AgentSelector LLM call failed, falling back to first agent");
        }

        // 4. Fallback：优先级最高的
        return candidates[0];
    }
}
```

### 2.3 DI 注册扩展

文件：`AgentPlatform.Core/Extensions/ServiceCollectionExtensions.cs`

```csharp
namespace AgentPlatform.Core.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAgentPlatformCore(this IServiceCollection services,
        IConfiguration configuration)
    {
        // LLM Client
        services.AddHttpClient<AnthropicLlmClient>();
        services.AddSingleton<ILlmClient>(sp =>
        {
            var http = sp.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(AnthropicLlmClient));
            var key = configuration["Anthropic:ApiKey"] ?? throw new InvalidOperationException("Missing Anthropic:ApiKey");
            var logger = sp.GetRequiredService<ILogger<AnthropicLlmClient>>();
            return new AnthropicLlmClient(http, key, logger);
        });

        // Registries
        services.AddSingleton<IAgentRegistry, AgentRegistry>();
        services.AddSingleton<IToolRegistry, ToolRegistry>();
        services.AddSingleton<AgentSelector>();

        // Memory
        services.AddSingleton<ISessionStore, RedisSessionStore>();
        services.AddSingleton<IMemoryService, MemoryService>();

        return services;
    }

    /// <summary>注册一个 Agent（Scoped，每次请求新实例）</summary>
    public static IServiceCollection AddAgent<TAgent>(this IServiceCollection services)
        where TAgent : class, IAgent
    {
        services.AddScoped<TAgent>();
        services.AddHostedService<AgentRegistrationService<TAgent>>();
        return services;
    }

    /// <summary>注册一个 Tool（Singleton）</summary>
    public static IServiceCollection AddTool<TTool>(this IServiceCollection services)
        where TTool : class, ITool
    {
        services.AddSingleton<TTool>();
        services.AddHostedService<ToolRegistrationService<TTool>>();
        return services;
    }
}
```

### 2.4 验收标准 Phase 2

- [ ] 可注册 2 个以上 Agent，`AgentRegistry.GetAll()` 正确返回
- [ ] `AgentSelector` 能根据消息内容路由到正确 Agent（编写单元测试覆盖）
- [ ] `BaseAgent` 的 Tool Calling 循环：工具被调用后结果正确回传给 LLM
- [ ] 单元测试覆盖 `BaseAgent` 的循环逻辑（用 mock LlmClient）

---

## Phase 3：Tool 工具系统

> 目标：实现 ToolRegistry + 5 个内置工具，Agent 可以实际执行外部操作。

### 3.1 Tool 接口

文件：`AgentPlatform.Core/Tools/ITool.cs`

```csharp
namespace AgentPlatform.Core.Tools;

public interface ITool
{
    string Name { get; }
    ToolDefinition Definition { get; }   // 含 Name、Description、InputSchema
    Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default);
}

public interface IToolRegistry
{
    void Register(ITool tool);
    ITool? Get(string name);
    IReadOnlyList<ITool> GetAll();
}

public class ToolRegistry : IToolRegistry
{
    private readonly Dictionary<string, ITool> _tools = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<ToolRegistry> _logger;

    public ToolRegistry(ILogger<ToolRegistry> logger) => _logger = logger;

    public void Register(ITool tool)
    {
        _tools[tool.Name] = tool;
        _logger.LogInformation("Registered tool: {Name}", tool.Name);
    }

    public ITool? Get(string name) => _tools.GetValueOrDefault(name);
    public IReadOnlyList<ITool> GetAll() => _tools.Values.ToList();
}
```

### 3.2 内置工具实现

**HTTP 请求工具**（`AgentPlatform.Tools/HttpRequestTool.cs`）

```csharp
public class HttpRequestTool : ITool
{
    public string Name => "http_request";
    public ToolDefinition Definition => new(
        Name: Name,
        Description: "发起 HTTP 请求（GET/POST/PUT/DELETE），返回响应内容",
        InputSchema: new
        {
            type = "object",
            properties = new
            {
                url = new { type = "string", description = "请求地址" },
                method = new { type = "string", @enum = new[] { "GET", "POST", "PUT", "DELETE" } },
                headers = new { type = "object", description = "请求头（可选）" },
                body = new { type = "string", description = "请求体（可选）" }
            },
            required = new[] { "url", "method" }
        }
    );

    private readonly HttpClient _http;
    public HttpRequestTool(HttpClient http) => _http = http;

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var url = input.GetProperty("url").GetString()!;
        var method = input.GetProperty("method").GetString()!;

        using var req = new HttpRequestMessage(new HttpMethod(method), url);

        if (input.TryGetProperty("headers", out var headers))
            foreach (var h in headers.EnumerateObject())
                req.Headers.TryAddWithoutValidation(h.Name, h.Value.GetString());

        if (input.TryGetProperty("body", out var body))
            req.Content = new StringContent(body.GetString()!, Encoding.UTF8, "application/json");

        var res = await _http.SendAsync(req, ct);
        var content = await res.Content.ReadAsStringAsync(ct);
        return new ToolResult(res.IsSuccessStatusCode, content,
            res.IsSuccessStatusCode ? null : $"HTTP {(int)res.StatusCode}");
    }
}
```

**文件读写工具**（`AgentPlatform.Tools/FileSystemTool.cs`）

```csharp
public class FileSystemTool : ITool
{
    public string Name => "file_system";
    private readonly string _basePath;  // 沙盒根目录，防止目录穿越

    public FileSystemTool(IConfiguration config)
        => _basePath = config["Tools:FileSystem:BasePath"] ?? Path.Combine(Path.GetTempPath(), "agent-files");

    public ToolDefinition Definition => new(
        Name: Name,
        Description: "读取或写入文件。action: read|write|list|delete",
        InputSchema: new
        {
            type = "object",
            properties = new
            {
                action = new { type = "string", @enum = new[] { "read", "write", "list", "delete" } },
                path = new { type = "string" },
                content = new { type = "string", description = "write 时必填" }
            },
            required = new[] { "action", "path" }
        }
    );

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var action = input.GetProperty("action").GetString()!;
        var relativePath = input.GetProperty("path").GetString()!;
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, relativePath));

        // 安全检查：防止目录穿越
        if (!fullPath.StartsWith(_basePath, StringComparison.OrdinalIgnoreCase))
            return new ToolResult(false, "访问被拒绝：路径超出沙盒范围", "SecurityError");

        return action switch
        {
            "read" => new ToolResult(true, await File.ReadAllTextAsync(fullPath, ct)),
            "write" => await WriteFileAsync(fullPath, input.GetProperty("content").GetString()!, ct),
            "list" => new ToolResult(true, string.Join("\n", Directory.GetFiles(fullPath))),
            "delete" => DeleteFile(fullPath),
            _ => new ToolResult(false, $"未知操作: {action}", "UnknownAction")
        };
    }

    private static async Task<ToolResult> WriteFileAsync(string path, string content, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content, ct);
        return new ToolResult(true, $"已写入：{path}");
    }

    private static ToolResult DeleteFile(string path)
    {
        File.Delete(path);
        return new ToolResult(true, $"已删除：{path}");
    }
}
```

**数据库查询工具**（`AgentPlatform.Tools/DatabaseQueryTool.cs`）

```csharp
/// <summary>只读查询，防止 Agent 误删数据</summary>
public class DatabaseQueryTool : ITool
{
    public string Name => "database_query";
    private readonly NpgsqlDataSource _db;

    public ToolDefinition Definition => new(
        Name: Name,
        Description: "执行 PostgreSQL 只读 SQL 查询，返回 JSON 格式结果",
        InputSchema: new
        {
            type = "object",
            properties = new
            {
                sql = new { type = "string", description = "SELECT 语句" },
                parameters = new { type = "array", description = "参数列表（可选）" }
            },
            required = new[] { "sql" }
        }
    );

    public DatabaseQueryTool(NpgsqlDataSource db) => _db = db;

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var sql = input.GetProperty("sql").GetString()!;

        // 安全：只允许 SELECT
        var trimmed = sql.TrimStart().ToUpperInvariant();
        if (!trimmed.StartsWith("SELECT"))
            return new ToolResult(false, "只允许 SELECT 查询", "SecurityError");

        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;

        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < reader.FieldCount; i++)
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }

        return new ToolResult(true, JsonSerializer.Serialize(rows));
    }
}
```

**代码执行工具**（`AgentPlatform.Tools/CodeExecutionTool.cs`）

```csharp
/// <summary>在隔离进程中执行 Python 脚本，5 秒超时</summary>
public class CodeExecutionTool : ITool
{
    public string Name => "execute_code";

    public ToolDefinition Definition => new(
        Name: Name,
        Description: "执行 Python 代码片段，返回 stdout 输出。适合数据处理、计算任务。",
        InputSchema: new
        {
            type = "object",
            properties = new
            {
                code = new { type = "string", description = "Python 代码" },
                timeout_seconds = new { type = "integer", @default = 5 }
            },
            required = new[] { "code" }
        }
    );

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var code = input.GetProperty("code").GetString()!;
        var timeout = input.TryGetProperty("timeout_seconds", out var t) ? t.GetInt32() : 5;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));

        var tempFile = Path.Combine(Path.GetTempPath(), $"agent_{Guid.NewGuid():N}.py");
        try
        {
            await File.WriteAllTextAsync(tempFile, code, cts.Token);
            var process = new Process
            {
                StartInfo = new ProcessStartInfo("python3", tempFile)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };
            process.Start();
            var stdout = await process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = await process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token);

            return process.ExitCode == 0
                ? new ToolResult(true, stdout)
                : new ToolResult(false, stderr, $"ExitCode={process.ExitCode}");
        }
        catch (OperationCanceledException)
        {
            return new ToolResult(false, "执行超时", "Timeout");
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
```

**Web 搜索工具**（`AgentPlatform.Tools/WebSearchTool.cs`）

```csharp
/// <summary>调用 Brave Search API（可替换为其他搜索服务）</summary>
public class WebSearchTool : ITool
{
    public string Name => "web_search";
    private readonly HttpClient _http;
    private readonly string _apiKey;

    public ToolDefinition Definition => new(
        Name: Name,
        Description: "搜索互联网，返回前 5 条相关结果的标题、摘要和 URL",
        InputSchema: new
        {
            type = "object",
            properties = new { query = new { type = "string" } },
            required = new[] { "query" }
        }
    );

    public WebSearchTool(HttpClient http, IConfiguration config)
    {
        _http = http;
        _apiKey = config["Tools:WebSearch:ApiKey"] ?? throw new InvalidOperationException("Missing WebSearch ApiKey");
    }

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var query = input.GetProperty("query").GetString()!;
        var url = $"https://api.search.brave.com/res/v1/web/search?q={Uri.EscapeDataString(query)}&count=5";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Add("Accept", "application/json");
        req.Headers.Add("X-Subscription-Token", _apiKey);

        var res = await _http.SendAsync(req, ct);
        res.EnsureSuccessStatusCode();

        var json = await res.Content.ReadFromJsonAsync<JsonElement>(ct);
        var results = json.GetProperty("web").GetProperty("results")
            .EnumerateArray()
            .Select(r => new
            {
                title = r.GetProperty("title").GetString(),
                description = r.GetProperty("description").GetString(),
                url = r.GetProperty("url").GetString()
            });

        return new ToolResult(true, JsonSerializer.Serialize(results));
    }
}
```

### 3.3 验收标准 Phase 3

- [ ] 5 个工具全部可独立单元测试
- [ ] `FileSystemTool` 路径穿越防护有测试覆盖
- [ ] `DatabaseQueryTool` 拒绝非 SELECT 语句有测试覆盖
- [ ] 一个测试 Agent 同时使用 `http_request` + `web_search`，能完成多轮工具调用

---

## Phase 4：会话与记忆系统

> 目标：会话历史持久化到 Redis，长期记忆存入 pgvector，跨会话召回。

### 4.1 会话存储（Redis）

文件：`AgentPlatform.Core/Memory/ISessionStore.cs`

```csharp
public interface ISessionStore
{
    Task<Session> GetOrCreateAsync(string sessionId, string userId, string channelId);
    Task AppendMessageAsync(string sessionId, LlmMessage message);
    Task<List<LlmMessage>> GetHistoryAsync(string sessionId, int maxMessages = 50);
    Task ClearAsync(string sessionId);
}

public record Session(string Id, string UserId, string ChannelId, DateTime CreatedAt, string? ActiveAgentName);
```

文件：`AgentPlatform.Core/Memory/RedisSessionStore.cs`

```csharp
public class RedisSessionStore : ISessionStore
{
    private readonly IConnectionMultiplexer _redis;
    private static readonly TimeSpan SessionTtl = TimeSpan.FromDays(7);

    public RedisSessionStore(IConnectionMultiplexer redis) => _redis = redis;

    public async Task<Session> GetOrCreateAsync(string sessionId, string userId, string channelId)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}:meta";
        var json = await db.StringGetAsync(key);

        if (json.HasValue)
            return JsonSerializer.Deserialize<Session>(json!)!;

        var session = new Session(sessionId, userId, channelId, DateTime.UtcNow, null);
        await db.StringSetAsync(key, JsonSerializer.Serialize(session), SessionTtl);
        return session;
    }

    public async Task AppendMessageAsync(string sessionId, LlmMessage message)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}:messages";
        await db.ListRightPushAsync(key, JsonSerializer.Serialize(message));
        await db.KeyExpireAsync(key, SessionTtl);
    }

    public async Task<List<LlmMessage>> GetHistoryAsync(string sessionId, int maxMessages = 50)
    {
        var db = _redis.GetDatabase();
        var key = $"session:{sessionId}:messages";
        // 取最近 N 条
        var entries = await db.ListRangeAsync(key, -maxMessages, -1);
        return entries.Select(e => JsonSerializer.Deserialize<LlmMessage>(e!)!).ToList();
    }

    public async Task ClearAsync(string sessionId)
    {
        var db = _redis.GetDatabase();
        await db.KeyDeleteAsync($"session:{sessionId}:messages");
        await db.KeyDeleteAsync($"session:{sessionId}:meta");
    }
}
```

### 4.2 长期记忆（pgvector）

文件：`AgentPlatform.Core/Memory/IMemoryService.cs`

```csharp
public interface IMemoryService
{
    /// <summary>保存一段记忆（自动生成 embedding）</summary>
    Task SaveAsync(string userId, string content, string? agentName = null);

    /// <summary>语义搜索最相关的记忆</summary>
    Task<List<MemoryEntry>> SearchAsync(string userId, string query, int topK = 5);

    Task DeleteAsync(string memoryId);
}

public record MemoryEntry(string Id, string Content, string? AgentName, DateTime CreatedAt, float Similarity);
```

文件：`AgentPlatform.Core/Memory/MemoryService.cs`

```csharp
public class MemoryService : IMemoryService
{
    private readonly NpgsqlDataSource _db;
    private readonly ILlmClient _llmClient;    // 用于生成 embedding（需单独 EmbeddingClient）
    private readonly IEmbeddingClient _embeddings;

    public MemoryService(NpgsqlDataSource db, IEmbeddingClient embeddings)
    {
        _db = db;
        _embeddings = embeddings;
    }

    public async Task SaveAsync(string userId, string content, string? agentName = null)
    {
        var embedding = await _embeddings.EmbedAsync(content);
        await using var conn = await _db.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO agent_memories (user_id, content, agent_name, embedding, created_at)
            VALUES ($1, $2, $3, $4, NOW())
            """;
        cmd.Parameters.AddWithValue(userId);
        cmd.Parameters.AddWithValue(content);
        cmd.Parameters.AddWithValue(agentName ?? (object)DBNull.Value);
        cmd.Parameters.AddWithValue(new Vector(embedding));
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task<List<MemoryEntry>> SearchAsync(string userId, string query, int topK = 5)
    {
        var queryEmbedding = await _embeddings.EmbedAsync(query);
        await using var conn = await _db.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, content, agent_name, created_at,
                   1 - (embedding <=> $1) AS similarity
            FROM agent_memories
            WHERE user_id = $2
            ORDER BY embedding <=> $1
            LIMIT $3
            """;
        cmd.Parameters.AddWithValue(new Vector(queryEmbedding));
        cmd.Parameters.AddWithValue(userId);
        cmd.Parameters.AddWithValue(topK);

        var results = new List<MemoryEntry>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            results.Add(new MemoryEntry(
                reader.GetString(0), reader.GetString(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetDateTime(3), (float)reader.GetDouble(4)));
        return results;
    }

    public async Task DeleteAsync(string memoryId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM agent_memories WHERE id = $1";
        cmd.Parameters.AddWithValue(memoryId);
        await cmd.ExecuteNonQueryAsync();
    }
}
```

### 4.3 验收标准 Phase 4

- [ ] 同一 Session 的历史消息能正确存入 Redis 并读取
- [ ] 长期记忆能保存和语义搜索（pgvector 已启用）
- [ ] `BaseAgent` 的 `OnBeforeRunAsync` 注入相关记忆到 System Prompt

---

## Phase 5：渠道接入层

> 目标：实现 REST API、Web WebSocket、Telegram 三个渠道，其余渠道按同样模式扩展。

### 5.1 统一渠道接口（TypeScript）

文件：`clients/sdk/src/types.ts`

```typescript
export interface IncomingMessage {
  channelId: string;
  sessionId: string;
  userId: string;
  content: string;
  metadata?: Record<string, unknown>;
}

export interface OutgoingMessage {
  sessionId: string;
  content: string;
  type: 'text' | 'markdown' | 'error';
}

export interface ChannelAdapter {
  name: string;
  start(): Promise<void>;
  stop(): Promise<void>;
  onMessage(handler: (msg: IncomingMessage) => Promise<OutgoingMessage>): void;
}
```

文件：`clients/sdk/src/gateway-client.ts`

```typescript
export class GatewayClient {
  constructor(private readonly baseUrl: string, private readonly apiKey: string) {}

  async sendMessage(msg: IncomingMessage): Promise<OutgoingMessage> {
    const res = await fetch(`${this.baseUrl}/api/messages`, {
      method: 'POST',
      headers: {
        'Content-Type': 'application/json',
        'X-Api-Key': this.apiKey,
      },
      body: JSON.stringify(msg),
    });
    if (!res.ok) throw new Error(`Gateway error: ${res.status}`);
    return res.json();
  }

  // WebSocket 流式接收
  streamMessage(sessionId: string): EventSource {
    return new EventSource(
      `${this.baseUrl}/api/messages/stream?sessionId=${sessionId}`,
      { headers: { 'X-Api-Key': this.apiKey } } as any
    );
  }
}
```

### 5.2 REST API 渠道（.NET）

文件：`AgentPlatform.Gateway/Endpoints/MessageEndpoints.cs`

```csharp
public static class MessageEndpoints
{
    public static void MapMessageEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/messages", async (
            IncomingMessageDto dto,
            GatewayService gateway,
            CancellationToken ct) =>
        {
            var response = await gateway.ProcessAsync(dto.ToDomain(), ct);
            return Results.Ok(new { content = response.Content, type = response.Type.ToString() });
        })
        .RequireAuthorization()
        .WithName("SendMessage");

        // SSE 流式响应
        app.MapGet("/api/messages/stream", async (
            string sessionId,
            GatewayService gateway,
            HttpContext ctx,
            CancellationToken ct) =>
        {
            ctx.Response.Headers.Append("Content-Type", "text/event-stream");
            ctx.Response.Headers.Append("Cache-Control", "no-cache");

            await foreach (var chunk in gateway.StreamAsync(sessionId, ct))
            {
                await ctx.Response.WriteAsync($"data: {chunk}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        });
    }
}
```

### 5.3 Telegram 渠道（TypeScript）

文件：`clients/sdk/src/channels/telegram-channel.ts`

```typescript
import { Bot } from 'grammy';
import type { ChannelAdapter, IncomingMessage, OutgoingMessage } from '../types';

export class TelegramChannel implements ChannelAdapter {
  readonly name = 'telegram';
  private bot: Bot;
  private handler?: (msg: IncomingMessage) => Promise<OutgoingMessage>;

  constructor(token: string) {
    this.bot = new Bot(token);
  }

  onMessage(handler: (msg: IncomingMessage) => Promise<OutgoingMessage>): void {
    this.handler = handler;

    this.bot.on('message:text', async (ctx) => {
      if (!this.handler) return;

      const incoming: IncomingMessage = {
        channelId: 'telegram',
        sessionId: `tg_${ctx.chat.id}`,
        userId: String(ctx.from?.id ?? ctx.chat.id),
        content: ctx.message.text,
        metadata: { chatId: ctx.chat.id },
      };

      try {
        const response = await this.handler(incoming);
        await ctx.reply(response.content, { parse_mode: 'Markdown' });
      } catch (err) {
        await ctx.reply('处理消息时出错，请稍后重试');
        console.error('Telegram handler error:', err);
      }
    });
  }

  async start(): Promise<void> {
    this.bot.start();
    console.log('Telegram channel started');
  }

  async stop(): Promise<void> {
    await this.bot.stop();
  }
}
```

### 5.4 飞书渠道（TypeScript）

文件：`clients/sdk/src/channels/feishu-channel.ts`

```typescript
// 飞书 Event Callback 模式
import express from 'express';
import type { ChannelAdapter, IncomingMessage } from '../types';

export class FeishuChannel implements ChannelAdapter {
  readonly name = 'feishu';
  private handler?: (msg: IncomingMessage) => Promise<{ content: string }>;

  constructor(
    private readonly appId: string,
    private readonly appSecret: string,
    private readonly port: number = 3001
  ) {}

  onMessage(handler: typeof this.handler): void {
    this.handler = handler;
  }

  async start(): Promise<void> {
    const app = express();
    app.use(express.json());

    app.post('/feishu/event', async (req, res) => {
      // 飞书 challenge 验证
      if (req.body.challenge) {
        res.json({ challenge: req.body.challenge });
        return;
      }

      const event = req.body.event;
      if (event?.type === 'im.message.receive_v1' && this.handler) {
        const incoming: IncomingMessage = {
          channelId: 'feishu',
          sessionId: `fs_${event.message.chat_id}`,
          userId: event.sender.sender_id.open_id,
          content: JSON.parse(event.message.content).text,
        };
        const response = await this.handler(incoming);
        await this.sendReply(event.message.message_id, response.content);
      }
      res.json({ code: 0 });
    });

    app.listen(this.port);
    console.log(`Feishu channel listening on port ${this.port}`);
  }

  private async sendReply(messageId: string, content: string): Promise<void> {
    const token = await this.getAccessToken();
    await fetch(`https://open.feishu.cn/open-apis/im/v1/messages/${messageId}/reply`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
      body: JSON.stringify({ content: JSON.stringify({ text: content }), msg_type: 'text' }),
    });
  }

  private async getAccessToken(): Promise<string> {
    const res = await fetch('https://open.feishu.cn/open-apis/auth/v3/tenant_access_token/internal', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ app_id: this.appId, app_secret: this.appSecret }),
    });
    const data = await res.json() as { tenant_access_token: string };
    return data.tenant_access_token;
  }

  async stop(): Promise<void> {}
}
```

### 5.5 验收标准 Phase 5

- [ ] REST API：Postman 能发消息并收到响应
- [ ] WebSocket/SSE：流式输出在浏览器 DevTools 可见
- [ ] Telegram：Bot 能正常收发消息
- [ ] 飞书：Event Callback 能接收消息并回复

---

## Phase 6：Web 管理界面

> 目标：一个简洁的 Web UI，能查看 Agent 列表、查看会话历史、发送测试消息。

### 6.1 技术选型

```
框架：React 18 + TypeScript + Vite
样式：Tailwind CSS
状态：Zustand
HTTP：TanStack Query
图标：Lucide React
```

### 6.2 核心页面

**① Agent 管理页**（`/agents`）
- 展示已注册 Agent 的名称、描述、支持渠道、当前状态
- 可启用/禁用某个 Agent

**② 会话列表**（`/sessions`）
- 按时间倒序列出所有会话
- 点击进入会话详情，查看完整对话历史

**③ 测试对话框**（`/playground`）
- 选择 Agent + 渠道
- 发消息、实时显示流式输出
- 显示工具调用记录（可展开查看 input/output）

**④ 工具管理**（`/tools`）
- 展示已注册工具列表
- 可以手动触发工具测试

### 6.3 设计规范

- 配色：深色主题，主色 `#6366F1`（Indigo），背景 `#0F0F14`，卡片 `#1A1A24`
- 字体：代码区域用 `JetBrains Mono`，正文用 `Inter`
- 工具调用展示用折叠面板（类似终端输出风格）
- 流式消息用打字机效果渲染

### 6.4 验收标准 Phase 6

- [ ] 三个核心页面可访问、数据从真实 API 加载
- [ ] Playground 能流式展示 Agent 响应
- [ ] 工具调用记录在对话中可见、可展开

---

## Phase 7：内置业务 Agent 示例

> 参考实现，展示如何基于 BaseAgent 快速开发一个业务 Agent。

### 示例：货运报价助手 Agent

文件：`AgentPlatform.Agents/FreightQuoteAgent.cs`

```csharp
public class FreightQuoteAgent : BaseAgent
{
    public override string Name => "freight-quote";
    public override string Description => "处理货运报价相关问题：解析邮件报价、比较运费、查询历史报价记录";
    public override string[] SupportedChannels => ["*"];
    public override int Priority => 10;

    protected override string SystemPrompt => """
        你是一个专业的货运报价助手，服务于货运代理公司。

        你的能力：
        1. 解析和提取邮件中的运费报价信息
        2. 比较不同承运商的报价
        3. 查询历史报价数据库
        4. 识别价格异常（与历史均价偏差超过 20% 时提醒）

        回复要求：
        - 用中文回复
        - 数字相关内容使用表格格式
        - 货币单位明确标注（USD/CNY/EUR）
        """;

    protected override IEnumerable<string> RequiredTools =>
        ["database_query", "http_request", "file_system"];

    public FreightQuoteAgent(ILlmClient llmClient, IToolRegistry toolRegistry,
        ILogger<FreightQuoteAgent> logger)
        : base(llmClient, toolRegistry, logger) { }

    // 在循环开始前，注入相关历史记忆
    protected override async Task OnBeforeRunAsync(AgentContext context,
        List<LlmMessage> messages, CancellationToken ct)
    {
        // 可在此注入用户相关的历史报价记忆
        // var memories = await _memoryService.SearchAsync(context.UserId, context.UserMessage);
        // if (memories.Any())
        //     messages.Insert(0, LlmMessage.User($"相关历史记录：{string.Join('\n', memories.Select(m => m.Content))}"));
    }
}
```

**注册方式**（在 `Program.cs`）：

```csharp
builder.Services.AddAgent<FreightQuoteAgent>();
builder.Services.AddTool<DatabaseQueryTool>();
builder.Services.AddTool<HttpRequestTool>();
builder.Services.AddTool<FileSystemTool>();
```

---

## 数据库 Schema

```sql
-- 启用 pgvector 扩展
CREATE EXTENSION IF NOT EXISTS vector;
CREATE EXTENSION IF NOT EXISTS "uuid-ossp";

-- 会话表
CREATE TABLE sessions (
    id          TEXT PRIMARY KEY,
    user_id     TEXT NOT NULL,
    channel_id  TEXT NOT NULL,
    created_at  TIMESTAMPTZ DEFAULT NOW(),
    updated_at  TIMESTAMPTZ DEFAULT NOW()
);

-- 消息记录（持久化，Redis 为热缓存）
CREATE TABLE messages (
    id          UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    session_id  TEXT NOT NULL REFERENCES sessions(id),
    role        TEXT NOT NULL,     -- 'user' | 'assistant' | 'tool'
    content     TEXT NOT NULL,
    agent_name  TEXT,
    created_at  TIMESTAMPTZ DEFAULT NOW()
);
CREATE INDEX idx_messages_session ON messages(session_id, created_at DESC);

-- 长期记忆（向量搜索）
CREATE TABLE agent_memories (
    id          UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    user_id     TEXT NOT NULL,
    content     TEXT NOT NULL,
    agent_name  TEXT,
    embedding   vector(1536),      -- OpenAI text-embedding-3-small 维度
    created_at  TIMESTAMPTZ DEFAULT NOW()
);
CREATE INDEX idx_memories_user ON agent_memories(user_id);
CREATE INDEX idx_memories_embedding ON agent_memories
    USING ivfflat (embedding vector_cosine_ops) WITH (lists = 100);

-- 工具调用日志
CREATE TABLE tool_calls (
    id          UUID PRIMARY KEY DEFAULT uuid_generate_v4(),
    session_id  TEXT NOT NULL,
    agent_name  TEXT NOT NULL,
    tool_name   TEXT NOT NULL,
    input       JSONB,
    output      TEXT,
    success     BOOLEAN,
    duration_ms INTEGER,
    created_at  TIMESTAMPTZ DEFAULT NOW()
);
CREATE INDEX idx_tool_calls_session ON tool_calls(session_id);
```

---

## 环境变量参考

```env
# LLM
ANTHROPIC__APIKEY=sk-ant-...
ANTHROPIC__DEFAULTMODEL=claude-sonnet-4-20250514

# 可选：OpenAI 兼容模型（DeepSeek / 阿里云等）
OPENAI_COMPAT__BASEURL=https://api.deepseek.com/v1
OPENAI_COMPAT__APIKEY=...
OPENAI_COMPAT__MODEL=deepseek-chat

# 数据库
DATABASE__CONNECTIONSTRING=Host=localhost;Database=agentplatform;Username=postgres;Password=...

# Redis
REDIS__CONNECTIONSTRING=localhost:6379

# 渠道
CHANNELS__TELEGRAM__TOKEN=...
CHANNELS__FEISHU__APPID=...
CHANNELS__FEISHU__APPSECRET=...

# 工具
TOOLS__WEBSEARCH__APIKEY=...
TOOLS__FILESYSTEM__BASEPATH=/data/agent-files

# 网关
GATEWAY__APIKEY=your-internal-api-key
GATEWAY__ALLOWEDORIGINS=http://localhost:5173
```

---

## 目录结构

```
AgentPlatform/
├── AgentPlatform.sln
├── AgentPlatform.Core/              # 核心抽象（接口、基类、模型）
│   ├── Models/
│   │   ├── Messages.cs
│   │   └── LlmModels.cs
│   ├── LLM/
│   │   ├── ILlmClient.cs
│   │   └── AnthropicLlmClient.cs
│   ├── Agents/
│   │   ├── IAgent.cs
│   │   ├── BaseAgent.cs
│   │   ├── AgentRegistry.cs
│   │   └── AgentSelector.cs
│   ├── Tools/
│   │   ├── ITool.cs
│   │   └── ToolRegistry.cs
│   ├── Memory/
│   │   ├── ISessionStore.cs
│   │   ├── RedisSessionStore.cs
│   │   ├── IMemoryService.cs
│   │   └── MemoryService.cs
│   └── Extensions/
│       └── ServiceCollectionExtensions.cs
├── AgentPlatform.Gateway/           # ASP.NET Core Web API
│   ├── Program.cs
│   ├── Endpoints/
│   │   └── MessageEndpoints.cs
│   └── Services/
│       └── GatewayService.cs
├── AgentPlatform.Agents/            # 业务 Agent 实现
│   └── FreightQuoteAgent.cs
├── AgentPlatform.Tools/             # 工具实现
│   ├── HttpRequestTool.cs
│   ├── FileSystemTool.cs
│   ├── DatabaseQueryTool.cs
│   ├── CodeExecutionTool.cs
│   └── WebSearchTool.cs
├── AgentPlatform.Tests/             # 单元测试
│   ├── BaseAgentTests.cs
│   ├── AgentSelectorTests.cs
│   └── ToolTests/
├── clients/
│   ├── sdk/                         # TypeScript SDK（供渠道和前端使用）
│   │   └── src/
│   │       ├── types.ts
│   │       ├── gateway-client.ts
│   │       └── channels/
│   │           ├── telegram-channel.ts
│   │           └── feishu-channel.ts
│   ├── web-ui/                      # React 管理后台
│   │   └── src/
│   │       ├── pages/
│   │       └── components/
│   └── cli/                         # 命令行客户端
├── docker/
│   ├── docker-compose.yml
│   └── init.sql                     # 数据库初始化脚本
└── README.md
```

---

## 执行说明

1. **按 Phase 顺序执行**，每个 Phase 的验收标准全部通过后再进入下一个
2. **Phase 1-4** 是纯后端，优先完成核心循环，不要急于做 UI
3. **单元测试是必须的**，尤其是 `BaseAgent` 循环和工具安全检查
4. **LLM 调用统一走 `ILlmClient`**，不要在业务代码里直接 `new HttpClient`
5. **每个 Agent 和 Tool 都应能独立注册/注销**，不允许硬编码依赖
6. **渠道扩展**：新增渠道只需实现 `ChannelAdapter` 接口，注册到 SDK 即可，无需修改后端
