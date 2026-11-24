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
});
