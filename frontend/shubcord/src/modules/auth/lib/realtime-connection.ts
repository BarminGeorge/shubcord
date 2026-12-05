import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import type { AuthSession } from './auth-storage';
import { createTypingIndicators } from './typing-indicators';

interface ActiveConnection {
  subscribedServer?: string;
  syncing: boolean;
  lifetime: AbortController;
  resyncing: boolean;
  pendingResync?: string;
  readingPresence: boolean;
  presenceDirty: boolean;
  lastTypingAt?: number;
}

interface RealtimeConnection {
  selectChannel: (serverId: string, channelId: string) => void;
  signalTyping: () => void;
  setOwnUserId: (userId: string) => void;
  stop: () => Promise<void>;
}

interface RealtimeEvents {
  connectionChanged: (connected: boolean) => void;
  serviceStateChanged: () => void;
  brokerEvent: (name: string, payload: unknown) => void;
  accessRevoked: (serverId: string) => void;
  resyncRequired: (serverId: string, signal: AbortSignal) => Promise<void>;
  presenceChanged: (serverId: string, onlineUserIds?: string[]) => void;
  clearPresence: () => void;
  typersChanged: (userIds: string[]) => void;
}

function getServerId(payload: unknown): string | undefined {
  if (
    payload &&
    typeof payload === 'object' &&
    'serverId' in payload &&
    typeof payload.serverId === 'string' &&
    payload.serverId
  ) {
    return payload.serverId;
  }
}

export function startRealtimeConnection(
  session: AuthSession,
  events: RealtimeEvents
): RealtimeConnection {
  const lifetime = new AbortController();
  const retryDelays = [1_000, 2_000, 5_000, 10_000];
  const maxRetryDelay = 30_000;
  let retryIndex = 0;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let selectedServer = '';
  let selectedChannel = '';
  let ownUserId = '';
  const typers = createTypingIndicators(events.typersChanged);
  let presenceEpoch = 0;
  let active: ActiveConnection | undefined;
  const connection = new HubConnectionBuilder()
    .withUrl('/hub', {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
      logMessageContent: false,
      accessTokenFactory: async (): Promise<string> => {
        const response = await fetch('/hub/ticket', {
          method: 'POST',
          headers: { Authorization: `Bearer ${session.accessToken}` },
          cache: 'no-store',
          signal: lifetime.signal,
        });
        if (!response.ok) {
          throw new Error('Could not obtain a realtime ticket.');
        }

        const data: unknown = await response.json();
        if (
          !data ||
          typeof data !== 'object' ||
          !('ticket' in data) ||
          typeof data.ticket !== 'string' ||
          !data.ticket
        ) {
          throw new Error('Invalid realtime ticket response.');
        }
        return data.ticket;
      },
    })
    .configureLogging(LogLevel.None)
    .build();

  function showPresence(serverId: string, result: unknown): void {
    if (
      getServerId(result) === serverId &&
      result &&
      typeof result === 'object' &&
      'onlineUserIds' in result &&
      Array.isArray(result.onlineUserIds) &&
      result.onlineUserIds.every((id: unknown) => typeof id === 'string')
    ) {
      events.presenceChanged(serverId, result.onlineUserIds);
    } else {
      events.presenceChanged(serverId);
    }
  }

  async function readPresence(socket: ActiveConnection): Promise<void> {
    if (socket.readingPresence) {
      return;
    }

    socket.readingPresence = true;
    try {
      while (
        active === socket &&
        socket.presenceDirty &&
        socket.subscribedServer === selectedServer
      ) {
        const serverId = selectedServer;
        const epoch = presenceEpoch;
        socket.presenceDirty = false;
        try {
          const snapshot: unknown = await connection.invoke('GetPresence', serverId);
          if (active === socket && epoch === presenceEpoch) {
            showPresence(serverId, snapshot);
          }
        } catch {
          if (active === socket && epoch === presenceEpoch) {
            events.presenceChanged(serverId);
          }
        }
      }
    } finally {
      socket.readingPresence = false;
    }
  }

  function refreshPresence(): void {
    const socket = active;
    if (!socket || !selectedServer) {
      return;
    }

    socket.presenceDirty = true;
    if (socket.subscribedServer === selectedServer) {
      void readPresence(socket);
    } else {
      void syncSubscription(socket);
    }
  }

  function refreshVisiblePresence(): void {
    if (document.visibilityState === 'visible') {
      refreshPresence();
    }
  }

  async function syncSubscription(socket: ActiveConnection): Promise<void> {
    if (socket.syncing) {
      return;
    }

    socket.syncing = true;
    let target = selectedServer;
    try {
      while (active === socket && (socket.subscribedServer ?? '') !== selectedServer) {
        target = selectedServer;
        if (socket.subscribedServer) {
          await connection.invoke('UnsubscribeServer', socket.subscribedServer);
          socket.subscribedServer = undefined;
        } else if (target) {
          const epoch = presenceEpoch;
          const snapshot: unknown = await connection.invoke('SubscribeServer', target);
          socket.subscribedServer = target;
          if (active === socket && target === selectedServer) {
            if (epoch === presenceEpoch) {
              showPresence(target, snapshot);
            } else {
              socket.presenceDirty = true;
            }
          }
        }
      }
    } catch {
      // A later selection or a new connection can attempt the subscription again.
    } finally {
      socket.syncing = false;
      if (active === socket) {
        if (target !== selectedServer) {
          void syncSubscription(socket);
        } else {
          void readPresence(socket);
        }
      }
    }
  }

  async function resync(socket: ActiveConnection): Promise<void> {
    if (socket.resyncing) {
      return;
    }
    socket.resyncing = true;
    try {
      while (active === socket && socket.pendingResync) {
        const serverId = socket.pendingResync;
        socket.pendingResync = undefined;
        if (serverId === selectedServer) {
          await events.resyncRequired(serverId, socket.lifetime.signal);
        }
      }
    } finally {
      socket.resyncing = false;
    }
  }

  function scheduleRetry(): void {
    if (lifetime.signal.aborted || retryTimer !== undefined) {
      return;
    }
    const delay = retryDelays[retryIndex] ?? maxRetryDelay;
    if (Date.now() + delay >= session.expiresAt) {
      return;
    }
    retryIndex = Math.min(retryIndex + 1, retryDelays.length);
    retryTimer = setTimeout(() => {
      retryTimer = undefined;
      connect();
    }, delay);
  }

  function connect(): void {
    if (!lifetime.signal.aborted && Date.now() < session.expiresAt) {
      void connection.start().then(() => {
        if (lifetime.signal.aborted) {
          return;
        }
        retryIndex = 0;
        active = {
          syncing: false,
          resyncing: false,
          readingPresence: false,
          presenceDirty: false,
          lifetime: new AbortController(),
        };
        events.connectionChanged(true);
        void syncSubscription(active);
      }, scheduleRetry);
    }
  }

  for (const name of [
    'ChannelCreated',
    'MemberJoined',
    'MemberLeft',
    'MessageCreated',
    'MessageEdited',
    'MessageDeleted',
    'ServerMembershipChanged',
  ]) {
    connection.on(name, (payload: unknown) => {
      if (active) {
        events.brokerEvent(name, payload);
      }
    });
  }
  connection.on('ServiceStateChanged', (payload: unknown) => {
    if (
      !active ||
      !payload ||
      typeof payload !== 'object' ||
      !('isAvailable' in payload) ||
      typeof payload.isAvailable !== 'boolean'
    ) {
      return;
    }
    presenceEpoch++;
    typers.clear();
    if (selectedServer) {
      events.presenceChanged(selectedServer);
    }
    events.serviceStateChanged();
    if (payload.isAvailable) {
      refreshPresence();
    }
  });
  connection.on('ServerAccessRevoked', (payload: unknown) => {
    const serverId = getServerId(payload);
    if (serverId && !lifetime.signal.aborted) {
      if (serverId === selectedServer) {
        presenceEpoch++;
        events.clearPresence();
        typers.clear();
      }
      events.accessRevoked(serverId);
    }
  });
  connection.on('ServerResyncRequired', (payload: unknown) => {
    const serverId = getServerId(payload);
    if (active && serverId && serverId === selectedServer) {
      active.pendingResync = serverId;
      active.lastTypingAt = undefined;
      typers.clear();
      presenceEpoch++;
      events.presenceChanged(serverId);
      const refreshed = resync(active);
      refreshPresence();
      return refreshed;
    }
  });
  connection.on('PresenceChanged', (payload: unknown) => {
    if (getServerId(payload) === selectedServer) {
      refreshPresence();
    }
  });
  connection.on('TypingStarted', (payload: unknown) => {
    if (
      !active ||
      !selectedChannel ||
      getServerId(payload) !== selectedServer ||
      !payload ||
      typeof payload !== 'object' ||
      !('channelId' in payload) ||
      payload.channelId !== selectedChannel ||
      !('userId' in payload) ||
      typeof payload.userId !== 'string' ||
      !payload.userId ||
      payload.userId === ownUserId ||
      !('expiresAt' in payload) ||
      typeof payload.expiresAt !== 'string'
    ) {
      return;
    }
    typers.add(payload.userId, Date.parse(payload.expiresAt));
  });
  connection.onclose(() => {
    active?.lifetime.abort();
    active = undefined;
    typers.clear();
    if (!lifetime.signal.aborted && selectedServer) {
      events.presenceChanged(selectedServer);
    }
    if (!lifetime.signal.aborted) {
      events.connectionChanged(false);
    }
    scheduleRetry();
  });
  const presenceTimer = setInterval(refreshVisiblePresence, 30_000);
  document.addEventListener('visibilitychange', refreshVisiblePresence);
  window.addEventListener('online', refreshVisiblePresence);
  connect();

  return {
    selectChannel(serverId, channelId): void {
      if (serverId !== selectedServer || channelId !== selectedChannel) {
        selectedChannel = channelId;
        typers.clear();
        if (active) {
          active.lastTypingAt = undefined;
        }
      }
      if (selectedServer !== serverId) {
        selectedServer = serverId;
        presenceEpoch++;
        events.clearPresence();
        if (active) {
          active.presenceDirty = Boolean(serverId) && active.subscribedServer === serverId;
        }
      }
      if (active) {
        void syncSubscription(active);
      }
    },
    signalTyping(): void {
      const now = Date.now();
      if (
        !active ||
        !selectedChannel ||
        active.subscribedServer !== selectedServer ||
        (active.lastTypingAt !== undefined && now - active.lastTypingAt < 3000)
      ) {
        return;
      }
      active.lastTypingAt = now;
      void connection.invoke('StartTyping', selectedServer, selectedChannel).catch(() => undefined);
    },
    setOwnUserId(userId): void {
      ownUserId = userId;
      typers.remove(userId);
    },
    async stop(): Promise<void> {
      active?.lifetime.abort();
      active = undefined;
      lifetime.abort();
      clearTimeout(retryTimer);
      clearInterval(presenceTimer);
      document.removeEventListener('visibilitychange', refreshVisiblePresence);
      window.removeEventListener('online', refreshVisiblePresence);
      events.clearPresence();
      typers.clear();
      await connection.stop().catch(() => undefined);
    },
  };
}
