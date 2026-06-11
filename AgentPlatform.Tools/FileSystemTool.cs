using System.Text.Json;
using AgentPlatform.Core.Models;
using AgentPlatform.Core.Tools;
using Microsoft.Extensions.Configuration;

namespace AgentPlatform.Tools;

public class FileSystemTool : ITool
{
    private readonly string _basePath;
    public string Name => "file_system";

    public FileSystemTool(IConfiguration config)
    {
        _basePath = Path.GetFullPath(config["Tools:FileSystem:BasePath"] ?? Path.Combine(Path.GetTempPath(), "agent-files"));
        Directory.CreateDirectory(_basePath);
    }

    public ToolDefinition Definition => new(Name, "读取或写入文件。action: read|write|list|delete", new
    {
        type = "object",
        properties = new
        {
            action = new { type = "string", @enum = new[] { "read", "write", "list", "delete" } },
            path = new { type = "string" },
            content = new { type = "string", description = "write 时必填" }
        },
        required = new[] { "action", "path" }
    });

    public async Task<ToolResult> ExecuteAsync(JsonElement input, CancellationToken ct = default)
    {
        var action = input.GetProperty("action").GetString()!;
        var relativePath = input.GetProperty("path").GetString()!;
        var fullPath = Path.GetFullPath(Path.Combine(_basePath, relativePath));
        if (!fullPath.StartsWith(_basePath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && !string.Equals(fullPath, _basePath, StringComparison.OrdinalIgnoreCase))
            return new ToolResult(false, "访问被拒绝：路径超出沙盒范围", "SecurityError");

        return action switch
        {
            "read" => File.Exists(fullPath) ? new ToolResult(true, await File.ReadAllTextAsync(fullPath, ct)) : new ToolResult(false, "文件不存在", "NotFound"),
            "write" => await WriteFileAsync(fullPath, input.GetProperty("content").GetString() ?? string.Empty, ct),
            "list" => Directory.Exists(fullPath) ? new ToolResult(true, string.Join("\n", Directory.GetFiles(fullPath).Select(Path.GetFileName))) : new ToolResult(false, "目录不存在", "NotFound"),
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
        if (File.Exists(path)) File.Delete(path);
        return new ToolResult(true, $"已删除：{path}");
    }
}
