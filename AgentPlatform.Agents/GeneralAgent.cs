using AgentPlatform.Core.Agents;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging;

namespace AgentPlatform.Agents;

public class GeneralAgent : BaseAgent
{
    public override string Name => "general";
    public override string Description => "通用问答 Agent，用于处理未匹配到专业 Agent 的消息";
    public override int Priority => 0;

    protected override string SystemPrompt => "你是 Agent Platform 的通用助手。请用中文简洁回答用户问题。";

    public GeneralAgent(ILlmClient llmClient, IToolRegistry toolRegistry, ILogger<GeneralAgent> logger)
        : base(llmClient, toolRegistry, logger) { }
}
