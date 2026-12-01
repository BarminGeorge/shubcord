import { type HubConnection, HubConnectionState } from '@microsoft/signalr';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { resetChat, useChatStore } from '../model/chat-store';
import { apiGetJournal, apiGetMessages, apiGetServers } from './chat-api';
import { attachChatRealtime } from './chat-realtime';

vi.mock('./chat-api', () => ({
  ChatApiError: class extends Error {
    status = 500;
  },
  apiGetMe: vi.fn(async () => ({ id: 'me-id', displayName: 'Me' })),
  apiGetServers: vi.fn(async () => [
    {
      id: 'server',
      name: 'Server',
      ownerId: 'me-id',
      channels: [
        { id: 'first', name: 'first' },
        { id: 'second', name: 'second' },
      ],
    },
    {
      id: 'other-server',
      name: 'Other server',
      ownerId: 'me-id',
      channels: [],
    },
  ]),
  apiGetMembers: vi.fn(async () => []),
  apiGetMessages: vi.fn(async () => []),
  apiGetJournal: vi.fn(async () => []),
}));

type Handler = (payload: unknown) => void;

function fakeConnection(): {
  connection: HubConnection;
  emit: (name: string, payload: unknown) => void;
} {
  const handlers = new Map<string, Handler>();
  const connection = {
    state: HubConnectionState.Connected,
    connectionId: 'connection',
    on: (name: string, handler: Handler): void => {
      handlers.set(name, handler);
    },
    invoke: vi.fn(async (_method: string, serverId: string) => ({
      serverId,
      onlineUserIds: ['me-id', 'other'],
    })),
  } as unknown as HubConnection;
  return { connection, emit: (name, payload): void => handlers.get(name)?.(payload) };
}

async function settle(): Promise<void> {
  await vi.waitFor(() => expect(useChatStore.getState().offline).toBe(false));
}

describe('chat realtime binding', () => {
  let dispose: () => void = () => undefined;

  beforeEach(() => {
    vi.clearAllMocks();
    resetChat();
  });

  afterEach(() => {
    dispose();
    vi.useRealTimers();
  });

  it('keeps the chat online and the presence list while switching channels', async () => {
    const { connection } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await settle();
    expect(useChatStore.getState().curChannelId).toBe('first');
    vi.mocked(apiGetServers).mockClear();
    vi.mocked(apiGetJournal).mockClear();

    useChatStore.setState({ curChannelId: 'second' });

    expect(useChatStore.getState().offline).toBe(false);
    expect(useChatStore.getState().onlineIds).toEqual(['me', 'other']);
    await vi.waitFor(() =>
      expect(apiGetMessages).toHaveBeenCalledWith('server', 'second', expect.anything())
    );
    expect(apiGetServers).not.toHaveBeenCalled();
    expect(apiGetJournal).not.toHaveBeenCalled();
    expect(useChatStore.getState().offline).toBe(false);
  });

  it('reloads the journal for edits and deletions but not for a new message', async () => {
    const { connection, emit } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await settle();
    vi.mocked(apiGetMessages).mockClear();
    vi.mocked(apiGetJournal).mockClear();

    emit('MessageCreated', { serverId: 'server', channelId: 'first' });
    await vi.waitFor(() => expect(apiGetMessages).toHaveBeenCalledTimes(1));
    expect(apiGetJournal).not.toHaveBeenCalled();

    emit('MessageEdited', { serverId: 'server', channelId: 'second' });
    await vi.waitFor(() => expect(apiGetJournal).toHaveBeenCalledTimes(1));
    expect(apiGetMessages).toHaveBeenCalledTimes(1);
  });

  it('clears cached data and switches away when access to the selected server is revoked', async () => {
    const { connection, emit } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await settle();
    const allowed = useChatStore.getState().servers.filter((server) => server.id !== 'server');
    await vi.mocked(apiGetServers).withImplementation(
      async () => allowed.map(({ id, name }) => ({ id, name, ownerId: 'me-id', channels: [] })),
      async () => {
        expect(useChatStore.getState().messages).toHaveProperty('server/first');

        emit('ServerAccessRevoked', { serverId: 'server', code: 'server.membership_required' });

        expect(useChatStore.getState().curServerId).toBe('other-server');
        expect(useChatStore.getState().messages).not.toHaveProperty('server/first');
        await settle();
        expect(useChatStore.getState().servers.map(({ id }) => id)).toEqual(['other-server']);
      }
    );
  });

  it('reloads the selected server and open channel after a resync request', async () => {
    const { connection, emit } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await settle();
    vi.mocked(apiGetServers).mockClear();
    vi.mocked(apiGetMessages).mockClear();

    emit('ServerResyncRequired', { serverId: 'server' });

    await vi.waitFor(() => {
      expect(apiGetServers).toHaveBeenCalled();
      expect(apiGetMessages).toHaveBeenCalledWith('server', 'first', expect.anything());
    });
  });

  it('limits outgoing typing and keeps only current, unexpired signals from other users', async () => {
    vi.useFakeTimers();
    const { connection, emit } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await vi.advanceTimersByTimeAsync(0);
    const { signalTyping } = useChatStore.getState();
    signalTyping();
    signalTyping();
    const typingCalls = vi
      .mocked(connection.invoke)
      .mock.calls.filter(([name]) => name === 'StartTyping');
    expect(typingCalls).toEqual([['StartTyping', 'server', 'first']]);

    function signal(userId: string, channelId: string, ttl: number): void {
      emit('TypingStarted', {
        serverId: 'server',
        channelId,
        userId,
        expiresAt: new Date(Date.now() + ttl).toISOString(),
      });
    }

    signal('me-id', 'first', 5000);
    signal('other', 'second', 5000);
    signal('other', 'first', -1);
    expect(useChatStore.getState().typers).toEqual([]);

    signal('other', 'first', 5000);
    signal('other', 'first', 2000);
    await vi.advanceTimersByTimeAsync(4999);
    expect(useChatStore.getState().typers).toEqual(['other']);
    await vi.advanceTimersByTimeAsync(1);
    expect(useChatStore.getState().typers).toEqual([]);

    signal('other', 'first', 5000);
    emit('ServerResyncRequired', { serverId: 'server' });
    expect(useChatStore.getState().typers).toEqual([]);
    signal('other', 'first', 5000);
    useChatStore.setState({ curChannelId: 'second' });
    expect(useChatStore.getState().typers).toEqual([]);
  });

  it('marks the chat offline and retries a failed subscription on the next refresh', async () => {
    vi.useFakeTimers();
    const { connection } = fakeConnection();
    vi.mocked(connection.invoke).mockRejectedValueOnce(new Error('service_unavailable'));
    dispose = attachChatRealtime(connection).dispose;
    await vi.advanceTimersByTimeAsync(0);

    expect(vi.mocked(connection.invoke).mock.calls).toEqual([['SubscribeServer', 'server']]);
    expect(useChatStore.getState().offline).toBe(true);

    await vi.advanceTimersByTimeAsync(30_000);

    expect(connection.invoke).toHaveBeenNthCalledWith(2, 'SubscribeServer', 'server');
    expect(useChatStore.getState().offline).toBe(false);
  });

  it('retries a failed unsubscribe before subscribing to the selected server', async () => {
    vi.useFakeTimers();
    const { connection } = fakeConnection();
    const binding = attachChatRealtime(connection);
    dispose = binding.dispose;
    await vi.advanceTimersByTimeAsync(0);
    expect(vi.mocked(connection.invoke).mock.calls).toEqual([['SubscribeServer', 'server']]);

    vi.mocked(connection.invoke).mockClear().mockRejectedValueOnce(new Error('Temporary error.'));
    useChatStore.setState({ curServerId: 'other-server' });
    await vi.advanceTimersByTimeAsync(0);
    expect(vi.mocked(connection.invoke).mock.calls).toEqual([['UnsubscribeServer', 'server']]);
    expect(useChatStore.getState().offline).toBe(true);

    await vi.advanceTimersByTimeAsync(30_000);

    expect(connection.invoke).toHaveBeenNthCalledWith(2, 'UnsubscribeServer', 'server');
    expect(connection.invoke).toHaveBeenNthCalledWith(3, 'SubscribeServer', 'other-server');
    expect(useChatStore.getState().offline).toBe(false);

    vi.mocked(connection.invoke).mockClear();
    binding.connected();
    await vi.advanceTimersByTimeAsync(0);
    expect(vi.mocked(connection.invoke).mock.calls).toEqual([['SubscribeServer', 'other-server']]);
  });

  it('marks presence stale on a failed periodic read and refreshes it when the tab becomes visible', async () => {
    vi.useFakeTimers();
    const visibility = vi.spyOn(document, 'visibilityState', 'get').mockReturnValue('visible');
    const { connection } = fakeConnection();
    try {
      dispose = attachChatRealtime(connection).dispose;
      await vi.advanceTimersByTimeAsync(0);
      expect(useChatStore.getState().presenceStale).toBe(false);

      vi.mocked(connection.invoke).mockRejectedValueOnce(new Error('service_unavailable'));
      await vi.advanceTimersByTimeAsync(30_000);
      expect(connection.invoke).toHaveBeenLastCalledWith('GetPresence', 'server');
      expect(useChatStore.getState()).toMatchObject({
        presenceStale: true,
        onlineIds: ['me', 'other'],
      });

      visibility.mockReturnValue('hidden');
      vi.mocked(connection.invoke).mockClear();
      await vi.advanceTimersByTimeAsync(30_000);
      expect(connection.invoke).not.toHaveBeenCalled();

      visibility.mockReturnValue('visible');
      vi.mocked(connection.invoke).mockResolvedValueOnce({ serverId: 'server', onlineUserIds: [] });
      document.dispatchEvent(new Event('visibilitychange'));
      await vi.advanceTimersByTimeAsync(0);
      expect(connection.invoke).toHaveBeenCalledWith('GetPresence', 'server');
      expect(useChatStore.getState()).toMatchObject({ presenceStale: false, onlineIds: [] });
    } finally {
      visibility.mockRestore();
    }
  });

  it('refreshes the server list for a membership event outside the selected server', async () => {
    const { connection, emit } = fakeConnection();
    dispose = attachChatRealtime(connection).dispose;
    await settle();
    const servers = (await apiGetServers(new AbortController().signal)).filter(
      ({ id }) => id === 'server'
    );

    await vi.mocked(apiGetServers).withImplementation(
      async () => servers,
      async () => {
        emit('ServerMembershipChanged', { serverId: 'other-server' });
        await vi.waitFor(() =>
          expect(useChatStore.getState().servers.map(({ id }) => id)).toEqual(['server'])
        );
        expect(useChatStore.getState().curServerId).toBe('server');
      }
    );
  });

  it('removes a subscription that completes after the user switches servers', async () => {
    vi.useFakeTimers();
    const { connection } = fakeConnection();
    let finishSubscribe = (): void => undefined;
    vi.mocked(connection.invoke).mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finishSubscribe = () => resolve({ serverId: 'server', onlineUserIds: [] });
        })
    );
    dispose = attachChatRealtime(connection).dispose;
    await vi.advanceTimersByTimeAsync(0);
    expect(vi.mocked(connection.invoke).mock.calls).toEqual([['SubscribeServer', 'server']]);

    useChatStore.setState({ curServerId: 'other-server' });
    finishSubscribe();
    await vi.advanceTimersByTimeAsync(0);

    expect(vi.mocked(connection.invoke).mock.calls).toEqual([
      ['SubscribeServer', 'server'],
      ['UnsubscribeServer', 'server'],
      ['SubscribeServer', 'other-server'],
    ]);
  });
});
