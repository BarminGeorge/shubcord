import { beforeEach, describe, expect, it } from 'vitest';

import { useChatStore } from './chat-store';

describe('chat-store', () => {
  beforeEach(() => {
    useChatStore.setState({
      view: 'chat',
      servers: [],
      curServerId: '',
      curChannelId: '',
      messages: {},
      logs: {},
      users: { me: { name: 'вы', img: null } },
      offline: false,
      navOpen: false,
      selectedMsgId: null,
      editingMsgId: null,
      dialog: null,
      typers: [],
      toasts: [],
    });
  });

  it('initializes with empty state', () => {
    const state = useChatStore.getState();
    expect(state.servers).toEqual([]);
    expect(state.curServerId).toBe('');
    expect(state.curChannelId).toBe('');
    expect(state.messages).toEqual({});
    expect(state.view).toBe('chat');
  });

  it('creates a new server with validation and activates it', () => {
    const { submitCreateServer } = useChatStore.getState();

    const shortOk = submitCreateServer('a');
    expect(shortOk).toBe(false);
    expect(useChatStore.getState().dialog?.err).toContain('от 2 до 40');

    const created = submitCreateServer('Курс по сетям');
    expect(created).toBe(true);

    const state = useChatStore.getState();
    expect(state.servers.length).toBe(1);

    const server = state.servers[0];
    expect(server?.name).toBe('Курс по сетям');
    expect(server?.owner).toBe('me');
    expect(server?.channels[0]?.name).toBe('общее');
    expect(state.curServerId).toBe(server?.id);
    expect(state.curChannelId).toBe('general');
  });

  it('sends and edits a message in an active channel', () => {
    const { submitCreateServer, sendMessage, startEdit, saveEdit } = useChatStore.getState();
    submitCreateServer('Сервер 1');

    sendMessage('Первое сообщение');
    const stateAfterSend = useChatStore.getState();
    const sid = stateAfterSend.curServerId;
    const list = stateAfterSend.messages[`${sid}/general`] ?? [];
    expect(list.length).toBe(1);

    const msg = list[0];
    expect(msg?.x).toBe('Первое сообщение');
    expect(msg?.st).toBe('sent');

    const targetId = msg?.id ?? 'm101';
    startEdit(targetId);
    expect(useChatStore.getState().editingMsgId).toBe(targetId);

    saveEdit('Исправленный текст');
    const updatedList = useChatStore.getState().messages[`${sid}/general`] ?? [];
    const updated = updatedList.find((m) => m.id === targetId);
    expect(updated?.x).toBe('Исправленный текст');
    expect(updated?.ed).toBe(true);
  });

  it('deletes a message and undoes deletion', () => {
    const { submitCreateServer, sendMessage, deleteMessage, undoDelete } = useChatStore.getState();
    submitCreateServer('Сервер 2');
    sendMessage('Текст для удаления');

    const sid = useChatStore.getState().curServerId;
    const list = useChatStore.getState().messages[`${sid}/general`] ?? [];
    const msg = list[0];
    const targetId = msg?.id ?? 'm101';

    deleteMessage(targetId);
    let updatedList = useChatStore.getState().messages[`${sid}/general`] ?? [];
    let updated = updatedList.find((m) => m.id === targetId);
    expect(updated?.del).toBe(true);
    expect(updated?.x).toBe('');

    undoDelete(targetId, 'Текст для удаления');
    updatedList = useChatStore.getState().messages[`${sid}/general`] ?? [];
    updated = updatedList.find((m) => m.id === targetId);
    expect(updated?.del).toBe(false);
    expect(updated?.x).toBe('Текст для удаления');
  });

  it('creates channels and switches between them', () => {
    const { submitCreateServer, submitCreateChannel, openChannel } = useChatStore.getState();
    submitCreateServer('Сервер 3');

    const created = submitCreateChannel('лабы');
    expect(created).toBe(true);

    const state = useChatStore.getState();
    const server = state.servers[0];
    expect(server?.channels.some((c) => c.name === 'лабы')).toBe(true);
    expect(state.curChannelId).not.toBe('general');

    const sid = server?.id ?? '';
    openChannel(sid, 'general');
    expect(useChatStore.getState().curChannelId).toBe('general');
  });

  it('queues messages when offline and marks sent when reconnected', () => {
    const { submitCreateServer, setOffline, sendMessage } = useChatStore.getState();
    submitCreateServer('Сервер 4');

    setOffline(true);
    sendMessage('Сообщение офлайн');

    const sid = useChatStore.getState().curServerId;
    let list = useChatStore.getState().messages[`${sid}/general`] ?? [];
    expect(list[0]?.st).toBe('queued');

    setOffline(false);
    list = useChatStore.getState().messages[`${sid}/general`] ?? [];
    expect(list[0]?.st).toBe('sent');
  });

  it('switches to journal view and back to chat', () => {
    const { submitCreateServer, openJournal, setView } = useChatStore.getState();
    submitCreateServer('Сервер 5');

    const sid = useChatStore.getState().curServerId;
    openJournal(sid);
    expect(useChatStore.getState().view).toBe('journal');

    setView('chat');
    expect(useChatStore.getState().view).toBe('chat');
  });

  it('leaves a server and returns to empty state when none left', () => {
    const { submitCreateServer, submitLeaveServer } = useChatStore.getState();
    submitCreateServer('Сервер для выхода');
    expect(useChatStore.getState().servers.length).toBe(1);

    submitLeaveServer();
    expect(useChatStore.getState().servers.length).toBe(0);
    expect(useChatStore.getState().curServerId).toBe('');
  });
});
