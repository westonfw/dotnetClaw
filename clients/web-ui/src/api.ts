import { GatewayClient, type AgentInfo, type IncomingMessage, type OutgoingMessage, type SessionInfo, type ToolInfo } from '@agent-platform/sdk';

const baseUrl = import.meta.env.VITE_GATEWAY_URL ?? window.location.origin;
const apiKey = import.meta.env.VITE_GATEWAY_API_KEY ?? '';

export const gateway = new GatewayClient(baseUrl, apiKey);
export type { AgentInfo, IncomingMessage, OutgoingMessage, SessionInfo, ToolInfo };
