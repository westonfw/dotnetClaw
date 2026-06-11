using AgentPlatform.Core.Agents;
using AgentPlatform.Core.Memory;
using AgentPlatform.Core.Tools;
using AgentPlatform.Gateway.Models;
using AgentPlatform.Gateway.Services;

namespace AgentPlatform.Gateway.Endpoints;

public static class MessageEndpoints
{
    public static void MapAgentPlatformEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/messages", async (IncomingMessageDto dto, GatewayService gateway, CancellationToken ct) =>
        {
            var response = await gateway.ProcessAsync(dto, ct);
            return Results.Ok(new OutgoingMessageDto(dto.SessionId, response.Content, response.Type.ToString().ToLowerInvariant(), response.Success, response.Error));
        }).WithName("SendMessage");

        app.MapGet("/api/messages/stream", async (string sessionId, GatewayService gateway, HttpContext ctx, CancellationToken ct) =>
        {
            ctx.Response.Headers.Append("Content-Type", "text/event-stream");
            ctx.Response.Headers.Append("Cache-Control", "no-cache");
            await foreach (var chunk in gateway.StreamAsync(sessionId, ct))
            {
                await ctx.Response.WriteAsync($"data: {chunk}\n\n", ct);
                await ctx.Response.Body.FlushAsync(ct);
            }
        }).WithName("StreamMessage");

        app.MapGet("/api/agents", (IAgentRegistry registry) => registry.GetAll()
            .Select(a => new AgentInfoDto(a.Name, a.Description, a.SupportedChannels, a.Priority)));

        app.MapGet("/api/tools", (IToolRegistry registry) => registry.GetAll()
            .Select(t => new ToolInfoDto(t.Name, t.Definition.Description, t.Definition.InputSchema)));

        app.MapGet("/api/sessions", async (ISessionStore store, CancellationToken ct) =>
            (await store.ListAsync(ct)).Select(s => new SessionInfoDto(s.Id, s.UserId, s.ChannelId, s.CreatedAt, s.ActiveAgentName)));

        app.MapGet("/api/sessions/{sessionId}/messages", async (string sessionId, ISessionStore store, CancellationToken ct) =>
            (await store.GetHistoryAsync(sessionId, ct: ct)).Select(m => new LlmMessageDto(m.Role, m.Content)));
    }
}
