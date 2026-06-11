import { Bot } from 'grammy';
import type { ChannelAdapter, IncomingMessage, OutgoingMessage } from '../types.js';

export class TelegramChannel implements ChannelAdapter {
  readonly name = 'telegram';
  private readonly bot: Bot;
  private handler?: (msg: IncomingMessage) => Promise<OutgoingMessage>;

  constructor(token: string) {
    this.bot = new Bot(token);
  }

  onMessage(handler: (msg: IncomingMessage) => Promise<OutgoingMessage>): void {
    this.handler = handler;
    this.bot.on('message:text', async (ctx) => {
      if (!this.handler) return;
      const incoming: IncomingMessage = {
        channelId: 'telegram',
        sessionId: `tg_${ctx.chat.id}`,
        userId: String(ctx.from?.id ?? ctx.chat.id),
        content: ctx.message.text,
        metadata: { chatId: ctx.chat.id },
      };
      try {
        const response = await this.handler(incoming);
        await ctx.reply(response.content, { parse_mode: response.type === 'markdown' ? 'Markdown' : undefined });
      } catch (err) {
        await ctx.reply('处理消息时出错，请稍后重试');
        console.error('Telegram handler error:', err);
      }
    });
  }

  async start(): Promise<void> {
    this.bot.start();
  }

  async stop(): Promise<void> {
    await this.bot.stop();
  }
}
