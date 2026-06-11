import type { AgentInfo, IncomingMessage, OutgoingMessage, SessionInfo, ToolInfo } from './types.js';

export class GatewayClient {
  constructor(private readonly baseUrl: string, private readonly apiKey: string) {}

  async sendMessage(msg: IncomingMessage): Promise<OutgoingMessage> {
    return this.request<OutgoingMessage>('/api/messages', {
      method: 'POST',
      body: JSON.stringify(msg),
    });
  }

  async listAgents(): Promise<AgentInfo[]> {
    return this.request<AgentInfo[]>('/api/agents');
  }

  async listTools(): Promise<ToolInfo[]> {
    return this.request<ToolInfo[]>('/api/tools');
  }

  async listSessions(): Promise<SessionInfo[]> {
    return this.request<SessionInfo[]>('/api/sessions');
  }

  streamMessage(sessionId: string): EventSource {
    const url = new URL('/api/messages/stream', this.baseUrl);
    url.searchParams.set('sessionId', sessionId);
    if (this.apiKey) url.searchParams.set('apiKey', this.apiKey);
    return new EventSource(url);
  }

  private async request<T>(path: string, init: RequestInit = {}): Promise<T> {
    const res = await fetch(new URL(path, this.baseUrl), {
      ...init,
      headers: {
        'Content-Type': 'application/json',
        'X-Api-Key': this.apiKey,
        ...init.headers,
      },
    });
    if (!res.ok) throw new Error(`Gateway error: ${res.status}`);
    return (await res.json()) as T;
  }
}
