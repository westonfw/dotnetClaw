import test from 'node:test';
import assert from 'node:assert/strict';
import { GatewayClient } from '../dist/gateway-client.js';

test('GatewayClient sends messages with api key header', async () => {
  const calls = [];
  globalThis.fetch = async (url, init) => {
    calls.push({ url, init });
    return new Response(JSON.stringify({ sessionId: 's1', content: 'ok', type: 'text' }), { status: 200 });
  };

  const client = new GatewayClient('http://localhost:5000', 'secret');
  const response = await client.sendMessage({ channelId: 'web', sessionId: 's1', userId: 'u1', content: 'hi' });

  assert.equal(response.content, 'ok');
  assert.equal(String(calls[0].url), 'http://localhost:5000/api/messages');
  assert.equal(calls[0].init.headers['X-Api-Key'], 'secret');
});
