import { QueryClient } from '@tanstack/react-query';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { resetChat, useChatStore } from '../model/chat-store';
import {
  apiGetJournal,
  apiGetMembers,
  apiGetMessages,
  apiGetServers,
  apiSendMessage,
} from './chat-api';
import { createChatRefresh } from './chat-realtime';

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
  apiSendMessage: vi.fn(async () => undefined),
}));

function connect(): ReturnType<typeof createChatRefresh> {
  const refresh = createChatRefresh(new QueryClient());
  refresh.connectionChanged(true);
  return refresh;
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
    const refresh = connect();
    dispose = refresh.dispose;
    await vi.waitFor(() => expect(useChatStore.getState().curServerId).toBe('server'));
    refresh.presenceChanged(true);
    await settle();
    expect(useChatStore.getState().curChannelId).toBe('first');
    vi.mocked(apiGetServers).mockClear();
    vi.mocked(apiGetJournal).mockClear();

    useChatStore.setState({ curChannelId: 'second' });

    expect(useChatStore.getState().offline).toBe(false);
    await vi.waitFor(() =>
      expect(apiGetMessages).toHaveBeenCalledWith('server', 'second', expect.anything())
    );
    expect(apiGetServers).not.toHaveBeenCalled();
    expect(apiGetJournal).not.toHaveBeenCalled();
    expect(useChatStore.getState().offline).toBe(false);
  });

  it('allows sending when the journal fails and members are still loading', async () => {
    const getMembers = vi.mocked(apiGetMembers);
    let finishMembers = (): void => undefined;
    getMembers.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finishMembers = () => resolve([]);
        })
    );
    vi.mocked(apiGetJournal).mockRejectedValueOnce(new Error('journal unavailable'));

    const refresh = connect();
    dispose = refresh.dispose;
    try {
      await vi.waitFor(() => expect(apiGetMembers).toHaveBeenCalled());
      refresh.presenceChanged(true);
      await settle();
      expect(await useChatStore.getState().sendMessage('hello')).toBe(true);
    } finally {
      finishMembers();
    }
  });

  it('reads only messages after sending', async () => {
    const refresh = connect();
    dispose = refresh.dispose;
    await vi.waitFor(() => expect(useChatStore.getState().curServerId).toBe('server'));
    refresh.presenceChanged(true);
    await settle();
    expect(apiGetServers).toHaveBeenCalledTimes(1);
    vi.clearAllMocks();

    expect(await useChatStore.getState().sendMessage('hello')).toBe(true);
    await vi.waitFor(() => expect(apiGetMessages).toHaveBeenCalledTimes(1));
    expect(apiSendMessage).toHaveBeenCalledWith('server', 'first', 'hello', undefined);
    expect(apiGetServers).not.toHaveBeenCalled();
    expect(apiGetMembers).not.toHaveBeenCalled();
    expect(apiGetJournal).not.toHaveBeenCalled();
  });

  it('reloads the journal for edits and deletions but not for a new message', async () => {
    const refresh = connect();
    dispose = refresh.dispose;
    await vi.waitFor(() => expect(useChatStore.getState().curServerId).toBe('server'));
    refresh.presenceChanged(true);
    await settle();
    vi.mocked(apiGetMessages).mockClear();
    vi.mocked(apiGetJournal).mockClear();

    refresh.receive('MessageCreated', { serverId: 'server', channelId: 'first' });
    await vi.waitFor(() => expect(apiGetMessages).toHaveBeenCalledTimes(1));
    expect(apiGetJournal).not.toHaveBeenCalled();

    refresh.receive('MessageEdited', { serverId: 'server', channelId: 'second' });
    await vi.waitFor(() => expect(apiGetJournal).toHaveBeenCalledTimes(1));
    expect(apiGetMessages).toHaveBeenCalledTimes(1);
  });
  it('rereads after a duplicate arrives during a read and uses the REST tombstone', async () => {
    const refresh = connect();
    dispose = refresh.dispose;
    await vi.waitFor(() => expect(useChatStore.getState().curServerId).toBe('server'));
    refresh.presenceChanged(true);
    await settle();
    const getMessages = vi.mocked(apiGetMessages);
    getMessages.mockClear();
    const message = {
      id: 'deleted-message',
      authorId: 'me-id',
      body: 'old body',
      createdAt: '2026-11-29T12:00:00Z',
      revision: 1,
    };
    let finish = (): void => undefined;
    getMessages
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            finish = () => resolve([message]);
          })
      )
      .mockResolvedValueOnce([
        { ...message, body: null, deletedAt: message.createdAt, revision: 2 },
      ]);
    const event = { serverId: 'server', channelId: 'first', body: 'old body' };

    refresh.receive('MessageCreated', event);
    await vi.waitFor(() => expect(getMessages).toHaveBeenCalledTimes(1));
    refresh.receive('MessageCreated', event);
    expect(getMessages).toHaveBeenCalledTimes(1);
    finish();

    await vi.waitFor(() =>
      expect(useChatStore.getState().messages['server/first']).toMatchObject([
        { id: 'deleted-message', x: '', del: true, revision: 2 },
      ])
    );
    expect(getMessages).toHaveBeenCalledTimes(2);
  });

  it('ignores a late REST response when the displayed channel changes', async () => {
    const refresh = connect();
    dispose = refresh.dispose;
    await vi.waitFor(() => expect(useChatStore.getState().curServerId).toBe('server'));
    refresh.presenceChanged(true);
    await settle();
    const getMessages = vi.mocked(apiGetMessages);
    getMessages.mockClear();
    let finish = (): void => undefined;
    getMessages.mockImplementationOnce(
      () =>
        new Promise((resolve) => {
          finish = () =>
            resolve([
              {
                id: 'late',
                authorId: 'me-id',
                body: 'stale',
                createdAt: '2026-11-29T12:00:00Z',
                revision: 1,
              },
            ]);
        })
    );

    refresh.receive('MessageCreated', { serverId: 'server', channelId: 'first' });
    await vi.waitFor(() => expect(getMessages).toHaveBeenCalledTimes(1));
    useChatStore.getState().openChannel('server', 'second');
    await vi.waitFor(() =>
      expect(getMessages).toHaveBeenCalledWith('server', 'second', expect.any(AbortSignal))
    );
    finish();
    expect(getMessages.mock.calls[0]?.[2].aborted).toBe(true);
    expect(useChatStore.getState().messages['server/first']).toEqual([]);
  });
});
