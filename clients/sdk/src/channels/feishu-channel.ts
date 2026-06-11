import express, { type Express } from 'express';
import type { Server } from 'node:http';
import type { ChannelAdapter, IncomingMessage, OutgoingMessage } from '../types.js';

export class FeishuChannel implements ChannelAdapter {
  readonly name = 'feishu';
  private handler?: (msg: IncomingMessage) => Promise<OutgoingMessage>;
  private app?: Express;
  private server?: Server;

  constructor(
    private readonly appId: string,
    private readonly appSecret: string,
    private readonly port: number = 3001,
  ) {}

  onMessage(handler: (msg: IncomingMessage) => Promise<OutgoingMessage>): void {
    this.handler = handler;
  }

  async start(): Promise<void> {
    this.app = express();
    this.app.use(express.json());
    this.app.post('/feishu/event', async (req, res) => {
      if (req.body.challenge) {
        res.json({ challenge: req.body.challenge });
        return;
      }
      const event = req.body.event;
      if (event?.type === 'im.message.receive_v1' && this.handler) {
        const incoming: IncomingMessage = {
          channelId: 'feishu',
          sessionId: `fs_${event.message.chat_id}`,
          userId: event.sender.sender_id.open_id,
          content: JSON.parse(event.message.content).text,
        };
        const response = await this.handler(incoming);
        await this.sendReply(event.message.message_id, response.content);
      }
      res.json({ code: 0 });
    });
    this.server = this.app.listen(this.port);
  }

  async stop(): Promise<void> {
    await new Promise<void>((resolve, reject) => {
      if (!this.server) return resolve();
      this.server.close((err) => (err ? reject(err) : resolve()));
    });
  }

  private async sendReply(messageId: string, content: string): Promise<void> {
    const token = await this.getAccessToken();
    await fetch(`https://open.feishu.cn/open-apis/im/v1/messages/${messageId}/reply`, {
      method: 'POST',
      headers: { Authorization: `Bearer ${token}`, 'Content-Type': 'application/json' },
      body: JSON.stringify({ content: JSON.stringify({ text: content }), msg_type: 'text' }),
    });
  }

  private async getAccessToken(): Promise<string> {
    const res = await fetch('https://open.feishu.cn/open-apis/auth/v3/tenant_access_token/internal', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ app_id: this.appId, app_secret: this.appSecret }),
    });
    if (!res.ok) throw new Error(`Feishu token error: ${res.status}`);
    const data = (await res.json()) as { tenant_access_token: string };
    return data.tenant_access_token;
  }
}
