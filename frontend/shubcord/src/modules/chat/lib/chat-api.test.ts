import { afterEach, expect, it, vi } from 'vitest';

import { apiSendMessage } from './chat-api';

vi.mock('~modules/auth', () => ({
  useAuthStore: { getState: () => ({ session: null }) },
}));

afterEach(() => vi.unstubAllGlobals());

it('sends the required UUID idempotency key with a new message', async () => {
  const fetch = vi.fn<typeof globalThis.fetch>(async () => new Response(null, { status: 201 }));
  vi.stubGlobal('fetch', fetch);

  await apiSendMessage('server', 'channel', 'hello');

  const [url, request] = fetch.mock.calls[0]!;
  expect(url).toBe('/api/v1/servers/server/channels/channel/messages');
  expect(new Headers(request?.headers).get('Idempotency-Key')).toMatch(
    /^[a-f0-9]{8}-[a-f0-9]{4}-4[a-f0-9]{3}-[89ab][a-f0-9]{3}-[a-f0-9]{12}$/i
  );
});
