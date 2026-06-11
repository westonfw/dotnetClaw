using System.Diagnostics;
using System.Text.Json;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;

namespace AgentPlatform.Tools;

public class CodeExecutionTool : ITool
{
    public string Name => "execute_code";
    public ToolDefinition Definition => new(Name, "执行 Python 代码片段，返回 stdout 输出。适合数据处理、计算任务。", new
    {
        type = "object",
        properties = new { code = new { type = "string", description = "Python 代码" }, timeout_seconds = new { type = "integer", @default = 5 } },
        required = new[] { "code" }
    });

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var code = input.GetProperty("code").GetString()!;
        var timeout = input.TryGetProperty("timeout_seconds", out var t) ? Math.Clamp(t.GetInt32(), 1, 30) : 5;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(timeout));
        var tempFile = Path.Combine(Path.GetTempPath(), $"agent_{Guid.NewGuid():N}.py");
        try
        {
            await File.WriteAllTextAsync(tempFile, code, cts.Token);
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo("python3", tempFile)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderrTask = process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token);
            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            return process.ExitCode == 0 ? new ToolResult(true, stdout) : new ToolResult(false, stderr, $"ExitCode={process.ExitCode}");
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
