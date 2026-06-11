# Agent Platform

全栈 Agent 平台示例，后端使用 .NET 10，前端/SDK 使用 TypeScript，外部服务通过配置接入。

## 快速开始

```bash
dotnet restore AgentPlatform.slnx
dotnet test AgentPlatform.Tests/AgentPlatform.Tests.csproj
npm install
npm run build
```

启动基础设施：

```bash
docker compose -f docker/docker-compose.yml up -d
```

常用环境变量见 `docs/agent-platform-dev-guide.md`。没有真实 Anthropic、Brave Search、Telegram 或飞书凭据时，自动化测试使用 mock/fake 验证代码路径。
