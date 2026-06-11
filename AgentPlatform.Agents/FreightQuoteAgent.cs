using AgentPlatform.Core.Agents;
using AgentPlatform.Core.LLM;
using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Logging;

namespace AgentPlatform.Agents;

public class FreightQuoteAgent : BaseAgent
{
    private readonly IMemoryService _memoryService;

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

    protected override IEnumerable<string> RequiredTools => ["database_query", "http_request", "file_system"];

    public FreightQuoteAgent(ILlmClient llmClient, IToolRegistry toolRegistry, IMemoryService memoryService, ILogger<FreightQuoteAgent> logger)
        : base(llmClient, toolRegistry, logger) => _memoryService = memoryService;

    protected override async Task OnBeforeRunAsync(AgentContext context, List<LlmMessage> messages, CancellationToken ct)
    {
        var memories = await _memoryService.SearchAsync(context.UserId, context.UserMessage, topK: 3, ct);
        if (memories.Count > 0)
        {
            var content = string.Join("\n", memories.Select(m => $"- {m.Content}"));
            messages.Insert(0, LlmMessage.User($"相关历史报价记忆：\n{content}"));
        }
    }

    protected override async Task OnAfterRunAsync(AgentContext context, AgentResponse response, CancellationToken ct)
    {
        if (response.Success && !string.IsNullOrWhiteSpace(response.Content))
            await _memoryService.SaveAsync(context.UserId, $"用户询价：{context.UserMessage}\n助手回复：{response.Content}", Name, ct);
    }
}
