import { create } from 'zustand';

import {
  type ApiServerResponse,
  apiCreateChannel,
  apiCreateInvite,
  apiCreateServer,
  apiDeleteMessage,
  apiEditMessage,
  apiJoinServer,
  apiLeaveServer,
  apiSendMessage,
} from '../lib/chat-api';
import type {
  ChatDataset,
  ChatMessage,
  ChatViewMode,
  DialogState,
  DialogType,
  LogEntry,
  Server,
  ToastItem,
  UserProfile,
} from './types';

interface ChatState {
  view: ChatViewMode;
  servers: Server[];
  curServerId: string;
  curChannelId: string;
  messages: Record<string, ChatMessage[]>;
  logs: Record<string, LogEntry[]>;
  users: Record<string, UserProfile>;
  meId: string;
  offline: boolean;
  presence: { serverId: string; onlineUserIds: string[]; stale: boolean } | null;
  navOpen: boolean;
  selectedMsgId: string | null;
  editingMsgId: string | null;
  dialog: DialogState | null;
  creatingServer: boolean;
  newLogId: string | null;
  typers: string[];
  toasts: ToastItem[];
  refreshRequest: readonly ChatDataset[];
  preferredServerId: string;
}

interface ChatStoreState extends ChatState {
  setView: (view: ChatViewMode) => void;
  openServer: (serverId: string) => void;
  openChannel: (serverId: string, channelId: string) => void;
  openJournal: (serverId: string) => void;
  setNavOpen: (open: boolean) => void;
  selectMessage: (id: string | null) => void;
  startEdit: (id: string) => void;
  cancelEdit: () => void;
  saveEdit: (text: string) => Promise<void>;
  sendMessage: (text: string, idempotencyKey?: string) => Promise<boolean>;
  deleteMessage: (id: string) => Promise<void>;
  openDialog: (type: DialogType, extra?: Partial<DialogState>) => void;
  closeDialog: () => void;
  submitCreateServer: (name: string) => Promise<boolean>;
  submitJoinServer: (code: string) => Promise<void>;
  submitCreateChannel: (name: string) => Promise<void>;
  submitLeaveServer: (sid?: string) => Promise<void>;
  addToast: (toast: Omit<ToastItem, 'id'>) => string;
  removeToast: (id: string) => void;
  setUserName: (name: string) => void;
}

let toastSeq = 1;
let sessionVersion = 0;

const createInitialState = (): ChatState => ({
  view: 'chat',
  servers: [],
  curServerId: '',
  curChannelId: '',
  messages: {},
  logs: {},
  users: { me: { name: 'вы', img: null } },
  meId: '',
  offline: true,
  presence: null,
  navOpen: false,
  selectedMsgId: null,
  editingMsgId: null,
  dialog: null,
  creatingServer: false,
  newLogId: null,
  typers: [],
  toasts: [],
  refreshRequest: [],
  preferredServerId: '',
});

export function resetChat(): void {
  sessionVersion += 1;
  useChatStore.setState(createInitialState());
}

export function mapServer(server: ApiServerResponse, meId: string, existing?: Server): Server {
  const channels =
    server.channels ??
    (server.defaultChannelId
      ? [{ id: server.defaultChannelId, name: server.defaultChannelName ?? 'общее' }]
      : []);
  return {
    id: server.id,
    name: server.name,
    img: existing?.img ?? null,
    owner: server.ownerId === meId ? 'me' : server.ownerId,
    members: existing?.members ?? [],
    open: existing?.open ?? false,
    channels,
  };
}

export const useChatStore = create<ChatStoreState>((set, get) => {
  function refresh(...refreshRequest: ChatDataset[]): void {
    set({ refreshRequest });
  }

  async function write(
    action: () => Promise<void>,
    message: string,
    ...datasets: ChatDataset[]
  ): Promise<boolean> {
    const version = sessionVersion;
    try {
      await action();
      if (version !== sessionVersion) {
        return false;
      }
      refresh(...datasets);
      return true;
    } catch {
      if (version === sessionVersion) {
        get().addToast({ ic: '✕', cls: 'err', text: message });
        refresh(...datasets);
      }
      return false;
    }
  }

  return {
    ...createInitialState(),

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

    saveEdit: async (text): Promise<void> => {
      const { offline, editingMsgId, curServerId, curChannelId, messages } = get();
      const message = messages[`${curServerId}/${curChannelId}`]?.find(
        (item) => item.id === editingMsgId
      );
      if (offline || !message || !text.trim() || message.x === text.trim()) {
        return;
      }
      if (
        (await write(
          () =>
            apiEditMessage(curServerId, curChannelId, message.id, text.trim(), message.revision),
          'Не удалось изменить сообщение. Данные будут обновлены.',
          'messages',
          'journal'
        )) &&
        get().editingMsgId === editingMsgId
      ) {
        set({ editingMsgId: null });
      }
    },

    sendMessage: async (text, idempotencyKey): Promise<boolean> => {
      const { offline, curServerId, curChannelId } = get();
      const body = text.trimEnd();
      if (offline || !curServerId || !curChannelId || !body.trim()) {
        return false;
      }
      return write(
        () => apiSendMessage(curServerId, curChannelId, body, idempotencyKey),
        'Не удалось отправить сообщение.',
        'messages'
      );
    },

    deleteMessage: async (id): Promise<void> => {
      const { offline, curServerId, curChannelId, messages, dialog } = get();
      const message = messages[`${curServerId}/${curChannelId}`]?.find((item) => item.id === id);
      if (offline || !message) {
        return;
      }
      if (
        (await write(
          () => apiDeleteMessage(curServerId, curChannelId, id, message.revision),
          'Не удалось удалить сообщение. Данные будут обновлены.',
          'messages',
          'journal'
        )) &&
        get().dialog === dialog
      ) {
        set({ dialog: null, selectedMsgId: null });
      }
    },

    openDialog: (type, extra): void => {
      const { curServerId, curChannelId, messages } = get();
      const sid = extra?.sid ?? curServerId;
      const own = messages[`${sid}/${curChannelId}`]
        ?.filter((item) => item.u === 'me' && !item.del)
        .pop();
      const dialog = { type, sid, mid: extra?.mid ?? own?.id, val: extra?.val ?? '' };
      set({ dialog });
      if (type === 'invite' && sid) {
        void apiCreateInvite(sid).then(
          ({ code }) => {
            if (get().dialog === dialog) {
              set({ dialog: { ...dialog, val: code } });
            }
          },
          () => {
            if (get().dialog === dialog) {
              set({ dialog: { ...dialog, err: 'Не удалось создать приглашение.' } });
            }
          }
        );
      }
    },

    closeDialog: (): void => set({ dialog: null }),

    submitCreateServer: async (name): Promise<boolean> => {
      const { creatingServer, dialog } = get();
      if (creatingServer) {
        return false;
      }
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
      const version = sessionVersion;
      set({ creatingServer: true });
      try {
        const created = await apiCreateServer(trimmed);
        if (version !== sessionVersion) {
          return false;
        }
        const server = { ...mapServer(created, get().meId), open: true };
        set((state) => ({
          servers: [...state.servers.filter((item) => item.id !== server.id), server],
          curServerId: server.id,
          curChannelId: server.channels[0]?.id ?? '',
          view: 'chat',
          dialog: state.dialog === dialog ? null : state.dialog,
        }));
        refresh('servers');
        return true;
      } catch {
        if (version === sessionVersion && get().dialog === dialog) {
          set({
            dialog: { type: 'createServer', val: trimmed, err: 'Не удалось создать сервер.' },
          });
        }
        return false;
      } finally {
        if (version === sessionVersion) {
          set({ creatingServer: false });
        }
      }
    },

    submitJoinServer: async (value): Promise<void> => {
      const code = value.trim();
      const dialog = get().dialog;
      if (!code) {
        set({ dialog: { type: 'join', val: code, err: 'Введите код приглашения.' } });
        return;
      }
      const version = sessionVersion;
      try {
        const { serverId } = await apiJoinServer(code);
        if (version === sessionVersion) {
          set({
            preferredServerId: serverId,
            dialog: get().dialog === dialog ? null : get().dialog,
          });
          refresh('servers');
        }
      } catch {
        if (version === sessionVersion && get().dialog === dialog) {
          set({
            dialog: {
              type: 'join',
              val: code,
              err: 'Не удалось войти. Проверьте код приглашения.',
            },
          });
        }
      }
    },

    submitCreateChannel: async (name): Promise<void> => {
      const { curServerId, dialog } = get();
      const serverId = dialog?.sid ?? curServerId;
      const clean = name.trim().toLowerCase().replace(/^#/, '').replace(/\s+/g, '-');
      if (!/^[а-яёa-z0-9-]{2,24}$/.test(clean)) {
        set({
          dialog: {
            type: 'createChannel',
            sid: serverId,
            val: clean,
            err: 'От 2 до 24 символов: строчные буквы, цифры и дефис.',
          },
        });
        return;
      }
      const version = sessionVersion;
      try {
        const channel = await apiCreateChannel(serverId, clean);
        if (version === sessionVersion) {
          set((state) => ({
            servers: state.servers.map((server) =>
              server.id === serverId
                ? {
                    ...server,
                    channels: [
                      ...server.channels.filter((item) => item.id !== channel.id),
                      channel,
                    ],
                  }
                : server
            ),
            dialog: state.dialog === dialog ? null : state.dialog,
          }));
          get().openChannel(serverId, channel.id);
          refresh('servers', 'journal');
        }
      } catch {
        if (version === sessionVersion && get().dialog === dialog) {
          set({
            dialog: {
              type: 'createChannel',
              sid: serverId,
              val: clean,
              err: 'Не удалось создать канал.',
            },
          });
        }
      }
    },

    submitLeaveServer: async (sid): Promise<void> => {
      const { curServerId, dialog } = get();
      const serverId = sid ?? curServerId;
      if (
        serverId &&
        (await write(() => apiLeaveServer(serverId), 'Не удалось выйти с сервера.', 'servers'))
      ) {
        removeServer(serverId);
        if (get().dialog === dialog) {
          set({ dialog: null });
        }
      }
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

    setUserName: (name: string): void => {
      set((state) => ({ users: { ...state.users, me: { name, img: null } } }));
    },
  };
});

export function removeServer(serverId: string): void {
  useChatStore.setState((state) => {
    const servers = state.servers.filter((server) => server.id !== serverId);
    const messages = Object.fromEntries(
      Object.entries(state.messages).filter(([key]) => !key.startsWith(`${serverId}/`))
    );
    const logs = { ...state.logs };
    delete logs[serverId];
    const remaining = {
      servers,
      messages,
      logs,
      dialog: state.dialog?.sid === serverId ? null : state.dialog,
    };
    if (state.curServerId !== serverId) {
      return remaining;
    }
    return {
      ...remaining,
      curServerId: servers[0]?.id ?? '',
      curChannelId: servers[0]?.channels[0]?.id ?? '',
      view: 'chat',
      editingMsgId: null,
      selectedMsgId: null,
    };
  });
}
