import { GatewayClient } from '@agent-platform/sdk';

const [message = '你好'] = process.argv.slice(2);
const client = new GatewayClient(process.env.GATEWAY_URL ?? 'http://localhost:5000', process.env.GATEWAY_API_KEY ?? '');

const response = await client.sendMessage({
  channelId: 'cli',
  sessionId: process.env.AGENT_SESSION_ID ?? `cli_${Date.now()}`,
  userId: process.env.USER ?? 'cli-user',
  content: message,
});

console.log(response.content);
