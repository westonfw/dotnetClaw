using System.Threading.Channels;
using AgentPlatform.Core.Agents;
using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Models;
using AgentPlatform.Gateway.Models;

namespace AgentPlatform.Gateway.Services;

public class GatewayService
{
    private readonly AgentSelector _selector;
    private readonly ISessionStore _sessions;
    private readonly ILogger<GatewayService> _logger;
    private readonly Channel<string> _stream = Channel.CreateUnbounded<string>();

    public GatewayService(AgentSelector selector, ISessionStore sessions, ILogger<GatewayService> logger)
    {
        _selector = selector;
        _sessions = sessions;
        _logger = logger;
    }

    public async Task<AgentResponse> ProcessAsync(IncomingMessageDto dto, CancellationToken ct = default)
    {
        var incoming = dto.ToDomain();
        await _sessions.GetOrCreateAsync(incoming.SessionId, incoming.UserId, incoming.ChannelId, ct);
        var history = await _sessions.GetHistoryAsync(incoming.SessionId, ct: ct);
        var agent = await _selector.SelectAsync(dto.Content, dto.ChannelId, dto.AgentName, ct);
        var context = new AgentContext(dto.SessionId, dto.UserId, dto.ChannelId, dto.Content, history, dto.Metadata);

        await _sessions.AppendMessageAsync(dto.SessionId, LlmMessage.User(dto.Content), ct);
        var response = await agent.RunAsync(context, ct);
        await _sessions.AppendMessageAsync(dto.SessionId, LlmMessage.Assistant(response.Content), ct);
        await _stream.Writer.WriteAsync(response.Content, ct);

        _logger.LogInformation("Processed message for session {SessionId} with agent {Agent}", dto.SessionId, agent.Name);
        return response;
    }

    public async IAsyncEnumerable<string> StreamAsync(string sessionId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct = default)
    {
        var history = await _sessions.GetHistoryAsync(sessionId, 10, ct);
        foreach (var message in history.Where(m => m.Role == "assistant"))
            yield return message.Content.ToString() ?? string.Empty;

        while (await _stream.Reader.WaitToReadAsync(ct))
        {
            while (_stream.Reader.TryRead(out var chunk)) yield return chunk;
        }
    }
}
