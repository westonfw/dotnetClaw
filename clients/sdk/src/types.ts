export interface IncomingMessage {
  channelId: string;
  sessionId: string;
  userId: string;
  content: string;
  metadata?: Record<string, unknown>;
  agentName?: string;
}

export interface OutgoingMessage {
  sessionId: string;
  content: string;
  type: 'text' | 'markdown' | 'error';
  success?: boolean;
  error?: string | null;
}

export interface AgentInfo {
  name: string;
  description: string;
  supportedChannels: string[];
  priority: number;
}

export interface ToolInfo {
  name: string;
  description: string;
  inputSchema: unknown;
}

export interface SessionInfo {
  id: string;
  userId: string;
  channelId: string;
  createdAt: string;
  activeAgentName?: string | null;
}

export interface ChannelAdapter {
  name: string;
  start(): Promise<void>;
  stop(): Promise<void>;
  onMessage(handler: (msg: IncomingMessage) => Promise<OutgoingMessage>): void;
}
