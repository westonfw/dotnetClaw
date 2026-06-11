using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging;

namespace AgentPlatform.Core.Agents;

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
    public virtual int MaxIterations => 10;
    protected abstract string SystemPrompt { get; }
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
        var tools = RequiredTools.Select(ToolRegistry.Get).Where(t => t is not null).Select(t => t!.Definition).ToList();
        var messages = new List<LlmMessage>(context.History) { LlmMessage.User(context.UserMessage) };
        await OnBeforeRunAsync(context, messages, ct);
        var systemPrompt = await BuildSystemPromptAsync(context, ct);

        var iterations = 0;
        while (iterations++ < MaxIterations)
        {
            var request = new LlmRequest(Model, messages, tools.Count > 0 ? tools : null, systemPrompt);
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

            if (!string.IsNullOrEmpty(response.Text)) messages.Add(LlmMessage.Assistant(response.Text));
            if (response.StopReason == "end_turn")
            {
                var result = new AgentResponse(true, response.Text ?? string.Empty);
                await OnAfterRunAsync(context, result, ct);
                return result;
            }

            if (response.StopReason == "tool_use" && response.ToolCalls?.Count > 0)
            {
                foreach (var toolCall in response.ToolCalls)
                {
                    var toolResult = await ExecuteToolAsync(toolCall, ct);
                    messages.Add(LlmMessage.ToolResult(toolCall.Id, toolResult.Content));
                    if (!toolResult.Success)
                        Logger.LogWarning("Tool {ToolName} failed: {Error}", toolCall.Name, toolResult.Error);
                }
                continue;
            }

            Logger.LogWarning("Agent {Name} loop ended unexpectedly: stop_reason={Reason}", Name, response.StopReason);
            break;
        }
        return new AgentResponse(false, "达到最大迭代次数，任务未完成", AgentResponseType.Error);
    }

    private async Task<ToolResult> ExecuteToolAsync(ToolCall toolCall, CancellationToken ct)
    {
        var tool = ToolRegistry.Get(toolCall.Name);
        if (tool is null) return new ToolResult(false, $"工具 {toolCall.Name} 未注册", "ToolNotFound");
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

    protected virtual Task<string> BuildSystemPromptAsync(AgentContext context, CancellationToken ct) => Task.FromResult(SystemPrompt);
    protected virtual Task OnBeforeRunAsync(AgentContext context, List<LlmMessage> messages, CancellationToken ct) => Task.CompletedTask;
    protected virtual Task OnAfterRunAsync(AgentContext context, AgentResponse response, CancellationToken ct) => Task.CompletedTask;
}
