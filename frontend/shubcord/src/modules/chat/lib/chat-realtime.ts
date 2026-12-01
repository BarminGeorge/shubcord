import { type HubConnection, HubConnectionState } from '@microsoft/signalr';

import { mapServer, removeServer, useChatStore } from '../model/chat-store';
import type { LogType, UserProfile } from '../model/types';
import {
  ChatApiError,
  apiGetJournal,
  apiGetMe,
  apiGetMembers,
  apiGetMessages,
  apiGetServers,
} from './chat-api';

const store = useChatStore;
const datasets = ['servers', 'messages', 'members', 'journal', 'presence'] as const;
type Dataset = (typeof datasets)[number];

const journalLabels = new Map<string, [LogType, string]>([
  ['ServerCreated', ['srv', 'создал сервер']],
  ['ChannelCreated', ['ch', 'создал канал']],
  ['InviteCreated', ['inv', 'создал приглашение']],
  ['MemberJoined', ['in', 'вступил на сервер']],
  ['MemberLeft', ['out', 'вышел с сервера']],
  ['MessageEdited', ['ed', 'изменил сообщение']],
  ['MessageDeleted', ['del', 'удалил сообщение']],
]);

function displayTime(value: string): string {
  return new Date(value).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
}

function serverEvent(payload: unknown): payload is { serverId: string } {
  return (
    typeof payload === 'object' &&
    payload !== null &&
    'serverId' in payload &&
    typeof payload.serverId === 'string'
  );
}

function presenceSnapshot(
  payload: unknown
): payload is { serverId: string; onlineUserIds: string[] } {
  return (
    serverEvent(payload) &&
    'onlineUserIds' in payload &&
    Array.isArray(payload.onlineUserIds) &&
    payload.onlineUserIds.every((userId: unknown) => typeof userId === 'string')
  );
}

export function attachChatRealtime(connection: HubConnection): {
  connected: () => void;
  disconnected: () => void;
  resumed: () => void;
  dispose: () => void;
} {
  const pending = new Set<Dataset>();
  let inflight: Dataset[] = [];
  const healthy = new Set<Dataset>();
  const typers = new Map<string, number>();
  let typingTimer: ReturnType<typeof setTimeout> | undefined;
  let lastTyping = 0;
  let reading = false;
  let disposed = false;
  let current = new AbortController();
  let subscribed: string | undefined;

  function schedule(...keys: Dataset[]): void {
    if (disposed) {
      return;
    }
    keys.forEach((key) => pending.add(key));
    if (!reading) {
      void refresh();
    }
  }

  async function refresh(): Promise<void> {
    reading = true;
    while (!disposed && pending.size) {
      const signal = current.signal;
      const keys = [...pending];
      inflight = keys;
      pending.clear();
      await Promise.all(
        keys.map(async (key) => {
          try {
            await read(key, signal);
            if (!signal.aborted) {
              healthy.add(key);
            }
          } catch (error) {
            if (signal.aborted) {
              return;
            }
            healthy.delete(key);
            if (key === 'presence') {
              store.setState({ presenceStale: true });
            }
            if (
              key !== 'servers' &&
              error instanceof ChatApiError &&
              [403, 404].includes(error.status)
            ) {
              schedule('servers');
            }
          }
        })
      );
      inflight = [];
      if (!signal.aborted) {
        store.setState({ offline: !datasets.every((key) => healthy.has(key)) });
      }
    }
    reading = false;
  }

  async function read(key: Dataset, signal: AbortSignal): Promise<void> {
    const { curServerId, curChannelId, meId } = store.getState();
    const serverId = curServerId;
    const channelId = curChannelId;
    const displayId = (id: string): string => (id === store.getState().meId ? 'me' : id);

    if (key === 'servers') {
      const profile = meId ? null : await apiGetMe(signal);
      const fresh = await apiGetServers(signal);
      if (signal.aborted) {
        return;
      }
      store.setState((state) => {
        const identity = profile?.id ?? state.meId;
        const servers = fresh.map((server) =>
          mapServer(
            server,
            identity,
            state.servers.find((entry) => entry.id === server.id)
          )
        );
        const selected =
          servers.find((server) => server.id === (state.preferredServerId || state.curServerId)) ??
          servers[0];
        const channel =
          selected?.channels.find((entry) => entry.id === state.curChannelId) ??
          selected?.channels[0];
        const serverChanged = state.curServerId !== (selected?.id ?? '');
        const allowed = new Set(servers.map((server) => server.id));
        return {
          meId: identity,
          users: profile
            ? { ...state.users, me: { name: profile.displayName, img: null } }
            : state.users,
          servers: servers.map((server) =>
            server.id === selected?.id ? { ...server, open: true } : server
          ),
          messages: Object.fromEntries(
            Object.entries(state.messages).filter(([id]) => allowed.has(id.split('/')[0] ?? ''))
          ),
          logs: Object.fromEntries(Object.entries(state.logs).filter(([id]) => allowed.has(id))),
          preferredServerId: '',
          curServerId: selected?.id ?? '',
          curChannelId: channel?.id ?? '',
          ...(serverChanged ? { view: 'chat', selectedMsgId: null, editingMsgId: null } : {}),
        };
      });
      return;
    }

    if (key === 'presence') {
      if (connection.state !== HubConnectionState.Connected) {
        throw new Error('Realtime is disconnected.');
      }
      const connectionId = connection.connectionId;
      let snapshot: unknown;
      if (subscribed !== serverId) {
        if (subscribed) {
          await connection.invoke('UnsubscribeServer', subscribed);
          if (connection.connectionId !== connectionId) {
            return;
          }
          subscribed = undefined;
        }
        if (!serverId || signal.aborted) {
          return;
        }
        snapshot = await connection.invoke('SubscribeServer', serverId);
        if (connection.connectionId === connectionId) {
          subscribed = serverId;
        }
      } else {
        try {
          snapshot = await connection.invoke('GetPresence', serverId);
        } catch (error) {
          if (
            connection.connectionId === connectionId &&
            error instanceof Error &&
            error.message.includes('subscription.required')
          ) {
            subscribed = undefined;
            schedule('presence');
          }
          throw error;
        }
      }
      if (!presenceSnapshot(snapshot) || snapshot.serverId !== serverId) {
        throw new Error('Invalid presence snapshot.');
      }
      if (!signal.aborted) {
        store.setState({ onlineIds: snapshot.onlineUserIds.map(displayId), presenceStale: false });
      }
      return;
    }

    if (!serverId) {
      return;
    }

    if (key === 'messages' && channelId) {
      const messages = await apiGetMessages(serverId, channelId, signal);
      if (!signal.aborted) {
        store.setState((state) => {
          const users = { ...state.users };
          const list = messages.reverse().map((message) => {
            const author = displayId(message.authorId);
            if (author !== 'me' && message.authorDisplayName) {
              users[author] = { name: message.authorDisplayName, img: null };
            }
            return {
              id: message.id,
              u: author,
              t: displayTime(message.createdAt),
              x: message.body ?? '',
              revision: message.revision,
              del: Boolean(message.deletedAt),
              ed: Boolean(message.editedAt),
            };
          });
          return { users, messages: { ...state.messages, [`${serverId}/${channelId}`]: list } };
        });
      }
    }

    if (key === 'members') {
      const members = await apiGetMembers(serverId, signal);
      if (!signal.aborted) {
        store.setState((state) => {
          const users: Record<string, UserProfile> = { ...state.users };
          const ids = members.map((member) => {
            const id = displayId(member.userId);
            users[id] = { name: member.displayName, img: null };
            return id;
          });
          return {
            users,
            servers: state.servers.map((server) =>
              server.id === serverId ? { ...server, members: ids } : server
            ),
          };
        });
      }
    }

    if (key === 'journal') {
      const entries = await apiGetJournal(serverId, signal);
      if (!signal.aborted) {
        store.setState((state) => ({
          logs: {
            ...state.logs,
            [serverId]: entries.reverse().flatMap((entry) => {
              const label = journalLabels.get(entry.type);
              if (!label) {
                return [];
              }
              return [
                {
                  id: entry.id,
                  ty: label[0],
                  who:
                    entry.actorId === state.meId ? 'me' : (entry.actorDisplayName ?? entry.actorId),
                  t: displayTime(entry.occurredAt),
                  x: entry.channelName ? `${label[1]} в #${entry.channelName}` : label[1],
                },
              ];
            }),
          },
        }));
      }
    }
  }

  function updateTypers(): void {
    clearTimeout(typingTimer);
    const now = Date.now();
    for (const [id, expiresAt] of typers) {
      if (expiresAt <= now) {
        typers.delete(id);
      }
    }
    store.setState({ typers: [...typers.keys()] });
    if (typers.size) {
      typingTimer = setTimeout(updateTypers, Math.min(...typers.values()) - now);
    }
  }

  function resetView(): void {
    current.abort();
    current = new AbortController();
    healthy.clear();
    lastTyping = 0;
    typers.clear();
    updateTypers();
    store.setState({ offline: true, presenceStale: true });
    schedule(...datasets);
  }

  // Navigation is not a connection problem: keep the online state and reload only what the new screen shows.
  function changeView(keys: Dataset[], serverChanged: boolean): void {
    const interrupted = inflight;
    current.abort();
    current = new AbortController();
    lastTyping = 0;
    typers.clear();
    updateTypers();
    if (serverChanged) {
      store.setState({ onlineIds: null, presenceStale: true });
    }
    schedule(...interrupted, ...keys);
  }

  const detach = store.subscribe((state, previous) => {
    const serverChanged = state.curServerId !== previous.curServerId;
    const channelChanged = state.curChannelId !== previous.curChannelId;
    const viewChanged = state.view !== previous.view;
    if (serverChanged || channelChanged || viewChanged) {
      const keys: Dataset[] = serverChanged ? ['messages', 'members', 'journal', 'presence'] : [];
      if (channelChanged) {
        keys.push('messages');
      }
      if (viewChanged) {
        keys.push('journal');
      }
      changeView(keys, serverChanged);
    } else if (state.refreshVersion !== previous.refreshVersion) {
      schedule(...datasets);
    }
  });

  function onServer(name: string, keys: Dataset[]): void {
    connection.on(name, (payload: unknown) => {
      if (serverEvent(payload) && payload.serverId === store.getState().curServerId) {
        schedule(...keys);
      }
    });
  }

  for (const name of ['MessageCreated', 'MessageEdited', 'MessageDeleted']) {
    // The journal shows edits and deletions only, so a new message does not reload it.
    const inJournal = journalLabels.has(name);
    connection.on(name, (payload: unknown) => {
      const state = store.getState();
      if (!serverEvent(payload) || payload.serverId !== state.curServerId) {
        return;
      }
      const keys: Dataset[] = inJournal ? ['journal'] : [];
      if ('channelId' in payload && payload.channelId === state.curChannelId) {
        keys.push('messages');
      }
      if (keys.length) {
        schedule(...keys);
      }
    });
  }
  onServer('MemberJoined', ['members', 'journal', 'presence']);
  onServer('MemberLeft', ['members', 'journal', 'presence']);
  onServer('ChannelCreated', ['servers', 'journal']);
  onServer('PresenceChanged', ['presence']);
  connection.on('ServerResyncRequired', (payload: unknown) => {
    if (serverEvent(payload) && payload.serverId === store.getState().curServerId) {
      lastTyping = 0;
      typers.clear();
      updateTypers();
      schedule(...datasets);
    }
  });
  connection.on('ServerMembershipChanged', () => schedule(...datasets));
  connection.on('ServerAccessRevoked', (payload: unknown) => {
    if (serverEvent(payload)) {
      removeServer(payload.serverId);
      resetView();
    }
  });
  connection.on('ServiceStateChanged', (payload: unknown) => {
    if (payload && typeof payload === 'object' && 'isAvailable' in payload) {
      resetView();
    }
  });
  connection.on('TypingStarted', (payload: unknown) => {
    const state = store.getState();
    if (
      !serverEvent(payload) ||
      payload.serverId !== state.curServerId ||
      !('channelId' in payload) ||
      payload.channelId !== state.curChannelId ||
      !('userId' in payload) ||
      typeof payload.userId !== 'string' ||
      !payload.userId ||
      payload.userId === state.meId ||
      !('expiresAt' in payload) ||
      typeof payload.expiresAt !== 'string'
    ) {
      return;
    }
    const expiresAt = Date.parse(payload.expiresAt);
    if (expiresAt > Date.now()) {
      typers.set(payload.userId, Math.max(typers.get(payload.userId) ?? 0, expiresAt));
      updateTypers();
    }
  });

  store.setState({
    signalTyping: (): void => {
      const { offline, curServerId, curChannelId } = store.getState();
      const now = Date.now();
      if (
        !offline &&
        curServerId &&
        curServerId === subscribed &&
        curChannelId &&
        now - lastTyping >= 3000
      ) {
        lastTyping = now;
        void connection.invoke('StartTyping', curServerId, curChannelId).catch(() => undefined);
      }
    },
  });

  function refreshVisible(): void {
    if (document.visibilityState !== 'hidden') {
      schedule(...datasets);
    }
  }

  const timer = setInterval(refreshVisible, 30_000);
  window.addEventListener('online', refreshVisible);
  window.addEventListener('offline', resetView);
  document.addEventListener('visibilitychange', refreshVisible);
  schedule(...datasets);

  return {
    connected: (): void => {
      subscribed = undefined;
      resetView();
    },
    disconnected: (): void => {
      subscribed = undefined;
      resetView();
    },
    resumed: (): void => {
      subscribed = undefined;
      schedule(...datasets);
    },
    dispose: (): void => {
      disposed = true;
      current.abort();
      detach();
      clearInterval(timer);
      clearTimeout(typingTimer);
      window.removeEventListener('online', refreshVisible);
      window.removeEventListener('offline', resetView);
      document.removeEventListener('visibilitychange', refreshVisible);
      store.setState({
        offline: true,
        typers: [],
        onlineIds: null,
        presenceStale: true,
        signalTyping: () => undefined,
      });
    },
  };
}
