import { beforeEach, describe, expect, it, vi } from 'vitest';

import {
  apiCreateChannel,
  apiCreateServer,
  apiDeleteMessage,
  apiEditMessage,
  apiLeaveServer,
  apiSendMessage,
} from '../lib/chat-api';
import { resetChat, useChatStore } from './chat-store';

vi.mock('../lib/chat-api', () => ({
  apiCreateChannel: vi.fn(),
  apiCreateServer: vi.fn(),
  apiDeleteMessage: vi.fn(),
  apiEditMessage: vi.fn(),
  apiLeaveServer: vi.fn(),
  apiSendMessage: vi.fn(),
}));

const serverId = '11111111-2222-4333-8444-555555555555';
const channelId = '11111111-2222-4333-8444-555555555556';
const otherChannelId = '11111111-2222-4333-8444-555555555557';
const userId = '11111111-2222-4333-8444-555555555558';
const key = `${serverId}/${channelId}`;

describe('chat-store', () => {
  beforeEach(() => {
    vi.resetAllMocks();
    resetChat();
    useChatStore.setState({ meId: userId });
    vi.mocked(apiCreateServer).mockImplementation(async (name) => ({
      id: serverId,
      name,
      ownerId: userId,
      defaultChannelId: channelId,
    }));
  });

  it('validates and activates a server after the API confirms creation', async () => {
    const { submitCreateServer } = useChatStore.getState();
    expect(await submitCreateServer('a')).toBe(false);
    expect(useChatStore.getState().dialog?.err).toContain('от 2 до 40');
    const created = submitCreateServer('Курс по сетям');
    expect(useChatStore.getState().curServerId).toBe('');
    expect(await created).toBe(true);
    expect(useChatStore.getState()).toMatchObject({
      curServerId: serverId,
      curChannelId: channelId,
      servers: [{ owner: 'me', name: 'Курс по сетям' }],
    });
  });

  it('blocks sending during resync and refreshes after a successful REST write', async () => {
    const { submitCreateServer, sendMessage } = useChatStore.getState();
    await submitCreateServer('Сервер');
    expect(await sendMessage('Черновик')).toBe(false);
    expect(apiSendMessage).not.toHaveBeenCalled();

    useChatStore.setState({ offline: false });
    const before = useChatStore.getState().refreshRequest;
    expect(await sendMessage('Черновик', userId)).toBe(true);
    expect(apiSendMessage).toHaveBeenCalledWith(serverId, channelId, 'Черновик', userId);
    expect(useChatStore.getState().refreshRequest).toEqual(['messages']);
    expect(useChatStore.getState().refreshRequest).not.toBe(before);
  });

  it('sends the loaded revision to the edit and delete endpoints', async () => {
    const { submitCreateServer, startEdit, saveEdit, deleteMessage } = useChatStore.getState();
    await submitCreateServer('Сервер');
    useChatStore.setState({
      offline: false,
      messages: {
        [key]: [{ id: 'message', u: 'me', t: '10:00', x: 'Исходный текст', revision: 3 }],
      },
    });
    startEdit('message');
    await saveEdit('Исправленный текст');
    await deleteMessage('message');
    expect(apiEditMessage).toHaveBeenCalledWith(
      serverId,
      channelId,
      'message',
      'Исправленный текст',
      3
    );
    expect(apiDeleteMessage).toHaveBeenCalledWith(serverId, channelId, 'message', 3);
  });

  it('switches to a real channel returned by app', async () => {
    const { submitCreateServer, submitCreateChannel, openChannel } = useChatStore.getState();
    await submitCreateServer('Сервер');
    vi.mocked(apiCreateChannel).mockResolvedValue({ id: otherChannelId, name: 'лабы' });
    await submitCreateChannel('лабы');
    expect(useChatStore.getState().curChannelId).toBe(otherChannelId);
    openChannel(serverId, channelId);
    expect(useChatStore.getState().curChannelId).toBe(channelId);
  });

  it('removes a server after REST confirms leaving', async () => {
    const { submitCreateServer, submitLeaveServer } = useChatStore.getState();
    await submitCreateServer('Сервер');
    await submitLeaveServer();
    expect(apiLeaveServer).toHaveBeenCalledWith(serverId);
    expect(useChatStore.getState().servers).toEqual([]);
    expect(useChatStore.getState().curServerId).toBe('');
  });
});
