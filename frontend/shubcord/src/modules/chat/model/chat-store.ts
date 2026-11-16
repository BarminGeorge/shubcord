import { create } from 'zustand';

import { apiCreateServer, apiGetMessages, apiGetServers, apiSendMessage } from '../lib/chat-api';
import { formatTimeNow } from '../lib/chat-utils';
import type {
  ChatMessage,
  ChatViewMode,
  DialogState,
  DialogType,
  LogEntry,
  LogType,
  Server,
  ToastItem,
  UserProfile,
} from './types';

interface ChatStoreState {
  view: ChatViewMode;
  servers: Server[];
  curServerId: string;
  curChannelId: string;
  messages: Record<string, ChatMessage[]>;
  logs: Record<string, LogEntry[]>;
  users: Record<string, UserProfile>;
  offline: boolean;
  navOpen: boolean;
  selectedMsgId: string | null;
  editingMsgId: string | null;
  dialog: DialogState | null;
  newLogId: string | null;
  typers: string[];
  toasts: ToastItem[];

  setView: (view: ChatViewMode) => void;
  openServer: (serverId: string) => void;
  openChannel: (serverId: string, channelId: string) => void;
  openJournal: (serverId: string) => void;
  setOffline: (offline: boolean) => void;
  setNavOpen: (open: boolean) => void;
  selectMessage: (id: string | null) => void;
  startEdit: (id: string) => void;
  cancelEdit: () => void;
  saveEdit: (text: string) => void;
  sendMessage: (text: string) => void;
  retryMessage: (id: string) => void;
  deleteMessage: (id: string) => void;
  undoDelete: (id: string, text: string) => void;
  openDialog: (type: DialogType, extra?: Partial<DialogState>) => void;
  closeDialog: () => void;
  submitCreateServer: (name: string) => boolean;
  submitJoinServer: (code: string) => boolean;
  submitCreateChannel: (name: string) => boolean;
  submitLeaveServer: (sid?: string) => void;
  addToast: (toast: Omit<ToastItem, 'id'>) => string;
  removeToast: (id: string) => void;
  setTypers: (typers: string[]) => void;
  setUserName: (name: string) => void;
  addLog: (ty: LogType, who: string, x: string) => void;
  initChat: () => Promise<void>;
}

let toastSeq = 1;
let serverSeq = 100;
let channelSeq = 100;
let messageSeq = 100;
let logItemSeq = 100;

export const useChatStore = create<ChatStoreState>((set, get) => ({
  view: 'chat',
  servers: [],
  curServerId: '',
  curChannelId: '',
  messages: {},
  logs: {},
  users: {
    me: { name: 'вы', img: null },
  },
  offline: false,
  navOpen: false,
  selectedMsgId: null,
  editingMsgId: null,
  dialog: null,
  newLogId: null,
  typers: [],
  toasts: [],

  setView: (view: ChatViewMode): void => {
    set({ view, navOpen: false, selectedMsgId: null, editingMsgId: null });
  },

  openServer: (serverId: string): void => {
    const { servers, curServerId } = get();
    const updated = servers.map((s) => {
      if (s.id === serverId) {
        return { ...s, open: !s.open };
      }
      return s;
    });

    const target = updated.find((s) => s.id === serverId);
    if (target && target.open && target.id !== curServerId) {
      const firstChannel = target.channels[0]?.id ?? '';
      target.channels = target.channels.map((c, i) => (i === 0 ? { ...c, unread: 0 } : c));
      set({
        servers: updated,
        curServerId: serverId,
        curChannelId: firstChannel,
        view: 'chat',
        selectedMsgId: null,
        editingMsgId: null,
      });
      return;
    }

    set({ servers: updated });
  },

  openChannel: (serverId: string, channelId: string): void => {
    const { servers } = get();
    const updated = servers.map((s) => {
      if (s.id === serverId) {
        return {
          ...s,
          open: true,
          channels: s.channels.map((c) => (c.id === channelId ? { ...c, unread: 0 } : c)),
        };
      }
      return s;
    });

    set({
      servers: updated,
      curServerId: serverId,
      curChannelId: channelId,
      view: 'chat',
      selectedMsgId: null,
      editingMsgId: null,
      navOpen: false,
    });
  },

  openJournal: (serverId: string): void => {
    set({
      curServerId: serverId,
      view: 'journal',
      selectedMsgId: null,
      editingMsgId: null,
      navOpen: false,
    });
  },

  setOffline: (offline: boolean): void => {
    const { messages, addToast } = get();
    set({ offline });

    if (!offline) {
      let count = 0;
      const updatedMessages = { ...messages };

      Object.keys(updatedMessages).forEach((key) => {
        const list = updatedMessages[key];
        if (!list) {
          return;
        }

        updatedMessages[key] = list.map((m) => {
          if (m.st === 'queued') {
            count += 1;
            return { ...m, st: 'sent' as const };
          }
          return m;
        });
      });

      set({ messages: updatedMessages });

      if (count > 0) {
        addToast({
          ic: '✓',
          cls: 'ok',
          text: `Связь восстановлена. Отправлено сообщений: ${count}.`,
        });
      } else {
        addToast({
          ic: '✓',
          cls: 'ok',
          text: 'Связь восстановлена.',
        });
      }
    }
  },

  setNavOpen: (navOpen: boolean): void => {
    set({ navOpen });
  },

  selectMessage: (selectedMsgId: string | null): void => {
    set({ selectedMsgId });
  },

  startEdit: (id: string): void => {
    set({ editingMsgId: id, selectedMsgId: null });
  },

  cancelEdit: (): void => {
    set({ editingMsgId: null });
  },

  saveEdit: (text: string): void => {
    const { editingMsgId, curServerId, curChannelId, messages, addLog, servers } = get();
    if (!editingMsgId) {
      return;
    }

    const key = `${curServerId}/${curChannelId}`;
    const list = messages[key] ?? [];
    const target = list.find((m) => m.id === editingMsgId);

    if (target && text.trim() && text.trim() !== target.x) {
      const updated = list.map((m) =>
        m.id === editingMsgId ? { ...m, x: text.trim(), ed: true } : m
      );
      set({
        messages: { ...messages, [key]: updated },
        editingMsgId: null,
      });

      const server = servers.find((s) => s.id === curServerId);
      const channel = server?.channels.find((c) => c.id === curChannelId);
      addLog('ed', 'me', `изменили сообщение в #${channel?.name ?? 'общее'}`);
    } else {
      set({ editingMsgId: null });
    }
  },

  sendMessage: (text: string): void => {
    const trimmed = text.replace(/\s+$/, '');
    if (!trimmed.trim()) {
      return;
    }

    const { curServerId, curChannelId, offline, messages } = get();
    if (!curServerId || !curChannelId) {
      return;
    }

    messageSeq += 1;
    const tempId = `m${messageSeq}`;
    const key = `${curServerId}/${curChannelId}`;
    const newMsg: ChatMessage = {
      id: tempId,
      u: 'me',
      t: formatTimeNow(),
      x: trimmed,
      st: offline ? 'queued' : 'sent',
      fresh: true,
    };

    const list = [...(messages[key] ?? []), newMsg];
    set({ messages: { ...messages, [key]: list } });

    if (!offline) {
      const isGuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
        curServerId
      );
      if (isGuid) {
        const channelGuid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i.test(
          curChannelId
        )
          ? curChannelId
          : undefined;

        apiSendMessage(curServerId, trimmed, channelGuid)
          .then((res) => {
            const st = get();
            const currentList = st.messages[key] ?? [];
            const updated = currentList.map((m) =>
              m.id === tempId ? { ...m, id: res.id, st: 'sent' as const } : m
            );
            set({ messages: { ...st.messages, [key]: updated } });
          })
          .catch(() => {
            // Keep local optimistic message
          });
      }
    }
  },

  retryMessage: (id: string): void => {
    const { curServerId, curChannelId, messages } = get();
    const key = `${curServerId}/${curChannelId}`;
    const list = messages[key] ?? [];
    const updated = list.map((m) => (m.id === id ? { ...m, st: 'sent' as const } : m));
    set({ messages: { ...messages, [key]: updated } });
  },

  deleteMessage: (id: string): void => {
    const { curServerId, curChannelId, messages, addLog, servers, addToast, undoDelete } = get();
    const key = `${curServerId}/${curChannelId}`;
    const list = messages[key] ?? [];
    const target = list.find((m) => m.id === id);

    if (!target) {
      return;
    }

    const savedText = target.x;
    const updated = list.map((m) => (m.id === id ? { ...m, del: true, x: '' } : m));

    set({
      messages: { ...messages, [key]: updated },
      dialog: null,
      selectedMsgId: null,
    });

    const server = servers.find((s) => s.id === curServerId);
    const channel = server?.channels.find((c) => c.id === curChannelId);
    addLog('del', 'me', `удалили сообщение в #${channel?.name ?? 'общее'}`);

    addToast({
      ic: '✕',
      cls: 'err',
      text: 'Сообщение удалено.',
      actLabel: 'отменить · z',
      onAction: () => {
        undoDelete(id, savedText);
      },
    });
  },

  undoDelete: (id: string, text: string): void => {
    const { curServerId, curChannelId, messages, logs } = get();
    const key = `${curServerId}/${curChannelId}`;
    const list = messages[key] ?? [];
    const updated = list.map((m) => (m.id === id ? { ...m, del: false, x: text } : m));

    const sLogs = logs[curServerId] ?? [];
    const poppedLogs = sLogs.slice(0, -1);

    set({
      messages: { ...messages, [key]: updated },
      logs: { ...logs, [curServerId]: poppedLogs },
    });
  },

  openDialog: (type: DialogType, extra?: Partial<DialogState>): void => {
    const { servers, curServerId } = get();

    let mid = extra?.mid;
    if (type === 'deleteMsg' && !mid && curServerId) {
      const channel = servers.find((s) => s.id === curServerId)?.channels[0]?.id ?? 'general';
      const key = `${curServerId}/${channel}`;
      const currentList = get().messages[key] ?? [];
      const own = currentList.filter((m) => m.u === 'me' && !m.del);
      const lastOwn = own[own.length - 1];
      if (lastOwn) {
        mid = lastOwn.id;
      }
    }

    const sid = extra?.sid ?? servers.find((s) => s.id === curServerId)?.id ?? servers[0]?.id;

    set({
      dialog: {
        type,
        sid,
        mid,
        val: extra?.val ?? '',
        err: extra?.err ?? null,
      },
    });
  },

  closeDialog: (): void => {
    set({ dialog: null });
  },

  submitCreateServer: (name: string): boolean => {
    const trimmed = name.trim();
    if (trimmed.length < 2 || trimmed.length > 40) {
      set({
        dialog: {
          type: 'createServer',
          val: trimmed,
          err: 'Название должно быть от 2 до 40 символов.',
        },
      });
      return false;
    }

    serverSeq += 1;
    const sid = `s${serverSeq}`;
    const prefixes = ['Q', 'W', 'T', 'Z'];
    const roots = ['NPXK', 'ARM', 'BRV'];
    const p = prefixes[serverSeq % 4] ?? 'K';
    const r = roots[serverSeq % 3] ?? 'QX';
    const code = `${p}${serverSeq % 9}-${r}-${10 + (serverSeq % 89)}`;

    const newServer: Server = {
      id: sid,
      name: trimmed,
      img: null,
      code,
      owner: 'me',
      members: ['me'],
      open: true,
      channels: [{ id: 'general', name: 'общее' }],
    };

    const { servers, messages, logs, addToast, addLog } = get();
    const updatedServers = servers.map((s) => ({ ...s, open: false })).concat(newServer);

    set({
      servers: updatedServers,
      curServerId: sid,
      curChannelId: 'general',
      view: 'chat',
      dialog: null,
      messages: { ...messages, [`${sid}/general`]: [] },
      logs: { ...logs, [sid]: [] },
    });

    addLog('srv', 'me', `создали сервер «${trimmed}»`);
    addLog('ch', 'me', 'создали канал #общее');

    addToast({
      ic: '✓',
      cls: 'ok',
      text: `Сервер «${trimmed}» создан. Пригласите людей кодом ${code}.`,
    });

    apiCreateServer(trimmed)
      .then((created) => {
        const st = get();
        const serverExists = st.servers.some((s) => s.id === sid);
        if (!serverExists) {
          return;
        }

        const backendServerId = created.id;
        const backendChannelId = created.defaultChannelId ?? 'general';
        const backendChannelName = created.defaultChannelName ?? 'общее';

        const updated = st.servers.map((s) => {
          if (s.id === sid) {
            return {
              ...s,
              id: backendServerId,
              channels: [{ id: backendChannelId, name: backendChannelName }],
            };
          }
          return s;
        });

        const updatedMessages = { ...st.messages };
        const generalMessages = updatedMessages[`${sid}/general`];
        if (generalMessages) {
          updatedMessages[`${backendServerId}/${backendChannelId}`] = generalMessages;
          delete updatedMessages[`${sid}/general`];
        }

        const updatedLogs = { ...st.logs };
        const sidLogs = updatedLogs[sid];
        if (sidLogs) {
          updatedLogs[backendServerId] = sidLogs;
          delete updatedLogs[sid];
        }

        set({
          servers: updated,
          curServerId: st.curServerId === sid ? backendServerId : st.curServerId,
          curChannelId:
            st.curServerId === sid && st.curChannelId === 'general'
              ? backendChannelId
              : st.curChannelId,
          messages: updatedMessages,
          logs: updatedLogs,
        });
      })
      .catch(() => {
        // Fallback to local server state
      });

    return true;
  },

  submitJoinServer: (inputCode: string): boolean => {
    const cleanCode = inputCode.toUpperCase().replace(/\s+/g, '');
    const { servers } = get();

    if (!cleanCode) {
      set({
        dialog: {
          type: 'join',
          val: cleanCode,
          err: 'Введите код приглашения.',
        },
      });
      return false;
    }

    const existing = servers.find((s) => s.code === cleanCode);
    if (existing) {
      set({
        dialog: {
          type: 'join',
          val: cleanCode,
          err: `Вы уже состоите в «${existing.name}».`,
        },
      });
      return false;
    }

    set({
      dialog: {
        type: 'join',
        val: cleanCode,
        err: 'Код не найден. Проверьте опечатку или попросите новый.',
      },
    });
    return false;
  },

  submitCreateChannel: (name: string): boolean => {
    const { servers, curServerId, dialog, messages, addLog, addToast } = get();
    const sid = dialog?.sid ?? curServerId;
    const server = servers.find((s) => s.id === sid);

    if (!server) {
      return false;
    }

    const clean = name.toLowerCase().replace(/^#/, '').replace(/\s+/g, '-');

    if (!/^[а-яёa-z0-9-]{2,24}$/.test(clean)) {
      set({
        dialog: {
          type: 'createChannel',
          sid,
          val: clean,
          err: 'От 2 до 24 символов: строчные буквы, цифры и дефис.',
        },
      });
      return false;
    }

    if (server.channels.some((c) => c.name === clean)) {
      set({
        dialog: {
          type: 'createChannel',
          sid,
          val: clean,
          err: `Канал #${clean} уже есть.`,
        },
      });
      return false;
    }

    channelSeq += 1;
    const cid = `c${channelSeq}`;
    const updatedChannels = [...server.channels, { id: cid, name: clean }];
    const updatedServers = servers.map((s) =>
      s.id === sid ? { ...s, channels: updatedChannels } : s
    );

    set({
      servers: updatedServers,
      curServerId: sid,
      curChannelId: cid,
      view: 'chat',
      dialog: null,
      messages: { ...messages, [`${sid}/${cid}`]: [] },
    });

    addLog('ch', 'me', `создали канал #${clean}`);

    addToast({
      ic: '✓',
      cls: 'ok',
      text: `Канал #${clean} создан.`,
    });

    return true;
  },

  submitLeaveServer: (sid?: string): void => {
    const { servers, curServerId, addToast } = get();
    const targetId = sid ?? curServerId;
    const target = servers.find((s) => s.id === targetId);
    const remaining = servers.filter((s) => s.id !== targetId);

    if (remaining.length > 0) {
      const first = remaining[0];
      if (first) {
        first.open = true;
        set({
          servers: remaining,
          curServerId: first.id,
          curChannelId: first.channels[0]?.id ?? 'general',
          view: 'chat',
          dialog: null,
        });
      }
    } else {
      set({
        servers: [],
        curServerId: '',
        curChannelId: '',
        dialog: null,
      });
    }

    addToast({
      ic: '›',
      cls: 'inf',
      text: `Вы вышли из «${target?.name ?? 'сервера'}».`,
    });
  },

  addToast: (toast: Omit<ToastItem, 'id'>): string => {
    toastSeq += 1;
    const id = `t${toastSeq}`;
    const item: ToastItem = { ...toast, id };
    set((state) => ({ toasts: [...state.toasts, item] }));

    setTimeout(() => {
      get().removeToast(id);
    }, 4500);

    return id;
  },

  removeToast: (id: string): void => {
    set((state) => ({ toasts: state.toasts.filter((t) => t.id !== id) }));
  },

  setTypers: (typers: string[]): void => {
    set({ typers });
  },

  setUserName: (name: string): void => {
    set((state) => ({
      users: {
        ...state.users,
        me: { ...state.users.me, name: name || 'вы', img: state.users.me?.img ?? null },
      },
    }));
  },

  addLog: (ty: LogType, who: string, x: string): void => {
    const { curServerId, logs } = get();
    if (!curServerId) {
      return;
    }

    logItemSeq += 1;
    const entry: LogEntry = {
      id: `l${logItemSeq}`,
      t: formatTimeNow(true),
      ty,
      who,
      x,
    };

    const serverLogs = logs[curServerId] ?? [];
    set({
      logs: { ...logs, [curServerId]: [...serverLogs, entry] },
      newLogId: entry.id,
    });

    setTimeout(() => {
      if (get().newLogId === entry.id) {
        set({ newLogId: null });
      }
    }, 2600);
  },

  initChat: async (): Promise<void> => {
    try {
      const apiServers = await apiGetServers();
      if (apiServers.length > 0) {
        const { servers: existingServers } = get();
        if (existingServers.length === 0) {
          const loaded: Server[] = apiServers.map((s, index) => {
            const channels =
              s.channels && s.channels.length > 0
                ? s.channels.map((c) => ({ id: c.id, name: c.name }))
                : [
                    {
                      id: s.defaultChannelId ?? 'general',
                      name: s.defaultChannelName ?? 'общее',
                    },
                  ];

            return {
              id: s.id,
              name: s.name,
              img: null,
              code: `SVR-${s.id.slice(0, 4).toUpperCase()}`,
              owner: 'me',
              members: ['me'],
              open: index === 0,
              channels,
            };
          });

          const firstServer = loaded[0];
          const firstChannel = firstServer?.channels[0]?.id ?? 'general';

          set({
            servers: loaded,
            curServerId: firstServer?.id ?? '',
            curChannelId: firstChannel,
          });

          if (firstServer) {
            apiGetMessages(firstServer.id, firstChannel)
              .then((apiMsgs) => {
                if (apiMsgs.length > 0) {
                  const key = `${firstServer.id}/${firstChannel}`;
                  const mappedMsgs: ChatMessage[] = apiMsgs.map((m) => ({
                    id: m.id,
                    u: 'me',
                    t: new Date(m.createdAt).toLocaleTimeString([], {
                      hour: '2-digit',
                      minute: '2-digit',
                    }),
                    x: m.body,
                    st: 'sent',
                  }));
                  const st = get();
                  set({ messages: { ...st.messages, [key]: mappedMsgs } });
                }
              })
              .catch(() => {});
          }
        }
      }
    } catch {
      // Backend offline or error: ignore
    }
  },
}));
