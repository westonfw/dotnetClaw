using AgentPlatform.Agents;
using AgentPlatform.Core.Extensions;
using AgentPlatform.Core.Tools;
using AgentPlatform.Gateway.Endpoints;
using AgentPlatform.Gateway.Middleware;
using AgentPlatform.Gateway.Services;
using AgentPlatform.Tools;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddOpenApi();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy => policy
        .WithOrigins(builder.Configuration.GetSection("Gateway:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
        .AllowAnyHeader()
        .AllowAnyMethod());
});

builder.Services.AddAgentPlatformCore(builder.Configuration);
builder.Services.AddSingleton<GatewayService>();
builder.Services.AddAgent<FreightQuoteAgent>();
builder.Services.AddAgent<GeneralAgent>();

builder.Services.AddHttpClient("tools");
builder.Services.AddSingleton<HttpRequestTool>(sp => new HttpRequestTool(sp.GetRequiredService<IHttpClientFactory>().CreateClient("tools")));
builder.Services.AddHostedService<ToolRegistrationService<HttpRequestTool>>();
builder.Services.AddTool<FileSystemTool>();
builder.Services.AddTool<CodeExecutionTool>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["Database:ConnectionString"]))
{
    builder.Services.AddTool<DatabaseQueryTool>();
}
builder.Services.AddSingleton<WebSearchTool>(sp => new WebSearchTool(sp.GetRequiredService<IHttpClientFactory>().CreateClient("tools"), sp.GetRequiredService<IConfiguration>()));
builder.Services.AddHostedService<ToolRegistrationService<WebSearchTool>>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors();
app.UseMiddleware<ApiKeyMiddleware>();
app.MapAgentPlatformEndpoints();
app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program;
