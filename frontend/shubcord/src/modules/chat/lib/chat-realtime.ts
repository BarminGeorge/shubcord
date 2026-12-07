import type { QueryClient } from '@tanstack/react-query';

import { mapServer, removeServer, useChatStore } from '../model/chat-store';
import type { ChatDataset, LogType, UserProfile } from '../model/types';
import {
  ChatApiError,
  apiGetJournal,
  apiGetMe,
  apiGetMembers,
  apiGetMessages,
  apiGetServers,
} from './chat-api';

const store = useChatStore;
const datasets: ChatDataset[] = ['servers', 'messages', 'members', 'journal'];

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

export function createChatRefresh(queryClient: QueryClient): {
  receive: (name: string, payload: unknown) => void;
  connectionChanged: (connected: boolean) => void;
  presenceChanged: (available: boolean) => void;
  resync: () => void;
  dispose: () => void;
} {
  const pending = new Set<ChatDataset>();
  const inflight = new Set<ChatDataset>();
  const healthy = new Set<ChatDataset>();
  let reading = false;
  let disposed = false;
  let current = new AbortController();
  let connected = false;
  let presenceAvailable = false;
  const scope = ['chat-realtime', crypto.randomUUID()];

  function updateAvailability(): void {
    const selectedServer = store.getState().curServerId;
    store.setState({
      offline:
        !connected ||
        (Boolean(selectedServer) && !presenceAvailable) ||
        !healthy.has('servers') ||
        !healthy.has('messages'),
    });
  }

  function fetchDataset<T>(key: string[], read: () => Promise<T>): Promise<T> {
    return queryClient.fetchQuery({
      queryKey: [...scope, ...key],
      queryFn: read,
      retry: false,
      staleTime: 0,
    });
  }

  function schedule(...keys: ChatDataset[]): void {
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
      keys.forEach((key) => inflight.add(key));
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
            if (
              key !== 'servers' &&
              error instanceof ChatApiError &&
              [403, 404].includes(error.status)
            ) {
              schedule('servers');
            }
          } finally {
            inflight.delete(key);
            if (!signal.aborted && (key === 'servers' || key === 'messages')) {
              updateAvailability();
            }
          }
        })
      );
    }
    reading = false;
  }

  async function read(key: ChatDataset, signal: AbortSignal): Promise<void> {
    const { curServerId, curChannelId, meId } = store.getState();
    const serverId = curServerId;
    const channelId = curChannelId;
    const displayId = (id: string): string => (id === store.getState().meId ? 'me' : id);

    if (key === 'servers') {
      const profile = meId ? null : await fetchDataset(['me'], () => apiGetMe(signal));
      const fresh = await fetchDataset(['servers'], () => apiGetServers(signal));
      if (signal.aborted) {
        return;
      }
      healthy.add('servers');
      inflight.delete('servers');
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

    if (!serverId) {
      return;
    }

    if (key === 'messages' && channelId) {
      const messages = await fetchDataset(['messages', serverId, channelId], () =>
        apiGetMessages(serverId, channelId, signal)
      );
      if (!signal.aborted) {
        store.setState((state) => {
          const users = { ...state.users };
          const list = messages
            .slice()
            .reverse()
            .map((message) => {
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
      const members = await fetchDataset(['members', serverId], () =>
        apiGetMembers(serverId, signal)
      );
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
      const entries = await fetchDataset(['journal', serverId], () =>
        apiGetJournal(serverId, signal)
      );
      if (!signal.aborted) {
        store.setState((state) => ({
          logs: {
            ...state.logs,
            [serverId]: entries
              .slice()
              .reverse()
              .flatMap((entry) => {
                const label = journalLabels.get(entry.type);
                if (!label) {
                  return [];
                }
                return [
                  {
                    id: entry.id,
                    ty: label[0],
                    who:
                      entry.actorId === state.meId
                        ? 'me'
                        : (entry.actorDisplayName ?? entry.actorId),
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

  function resetView(): void {
    current.abort();
    current = new AbortController();
    void queryClient.cancelQueries({ queryKey: scope });
    healthy.clear();
    updateAvailability();
    schedule(...datasets);
  }

  function changeView(keys: ChatDataset[], serverChanged: boolean): void {
    current.abort();
    current = new AbortController();
    void queryClient.cancelQueries({ queryKey: scope });
    if (serverChanged) {
      presenceAvailable = false;
      healthy.delete('messages');
      updateAvailability();
    }
    schedule(...inflight, ...keys);
  }

  const detach = store.subscribe((state, previous) => {
    const serverChanged = state.curServerId !== previous.curServerId;
    const channelChanged = state.curChannelId !== previous.curChannelId;
    const viewChanged = state.view !== previous.view;
    if (serverChanged || channelChanged || viewChanged) {
      const keys: ChatDataset[] = serverChanged ? ['messages', 'members', 'journal'] : [];
      if (channelChanged) {
        keys.push('messages');
      }
      if (viewChanged) {
        keys.push('journal');
      }
      changeView(keys, serverChanged);
    }
    if (state.refreshRequest !== previous.refreshRequest && state.refreshRequest.length) {
      schedule(...state.refreshRequest);
    }
  });

  function receive(name: string, payload: unknown): void {
    if (disposed || !serverEvent(payload)) {
      return;
    }
    const state = store.getState();
    if (name === 'ServerAccessRevoked') {
      removeServer(payload.serverId);
      resetView();
      return;
    }
    if (name === 'ServerMembershipChanged') {
      schedule(...datasets);
      return;
    }
    if (payload.serverId !== state.curServerId) {
      return;
    }

    switch (name) {
      case 'ServerResyncRequired':
        resetView();
        break;
      case 'ChannelCreated':
        schedule('servers', 'journal');
        break;
      case 'MemberJoined':
      case 'MemberLeft':
        schedule('members', 'journal');
        break;
      case 'MessageEdited':
      case 'MessageDeleted':
        if ('channelId' in payload && payload.channelId === state.curChannelId) {
          schedule('messages', 'journal');
        } else {
          schedule('journal');
        }
        break;
      case 'MessageCreated':
        if ('channelId' in payload && payload.channelId === state.curChannelId) {
          schedule('messages');
        }
        break;
    }
  }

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
    receive,
    resync: resetView,
    connectionChanged: (available): void => {
      connected = available;
      presenceAvailable = false;
      resetView();
    },
    presenceChanged: (available): void => {
      presenceAvailable = available;
      updateAvailability();
    },
    dispose: (): void => {
      disposed = true;
      current.abort();
      detach();
      queryClient.removeQueries({ queryKey: scope });
      clearInterval(timer);
      window.removeEventListener('online', refreshVisible);
      window.removeEventListener('offline', resetView);
      document.removeEventListener('visibilitychange', refreshVisible);
    },
  };
}
