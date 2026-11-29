import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import type { AuthSession } from './auth-storage';

interface ActiveConnection {
  subscribedServer?: string;
  syncing: boolean;
  lifetime: AbortController;
  resyncing: boolean;
  pendingResync?: string;
  readingPresence: boolean;
  presenceDirty: boolean;
}

interface RealtimeConnection {
  selectServer: (serverId: string) => void;
  stop: () => Promise<void>;
}

interface MembershipEvents {
  accessRevoked: (serverId: string) => void;
  resyncRequired: (serverId: string, signal: AbortSignal) => Promise<void>;
  presenceChanged: (serverId: string, onlineUserIds?: string[]) => void;
  clearPresence: () => void;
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
  membership: MembershipEvents
): RealtimeConnection {
  const lifetime = new AbortController();
  const retryDelays = [1_000, 2_000, 5_000, 10_000];
  const maxRetryDelay = 30_000;
  let retryIndex = 0;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let selectedServer = '';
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
      membership.presenceChanged(serverId, result.onlineUserIds);
    } else {
      membership.presenceChanged(serverId);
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
            membership.presenceChanged(serverId);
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
          await membership.resyncRequired(serverId, socket.lifetime.signal);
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
        void syncSubscription(active);
      }, scheduleRetry);
    }
  }

  connection.on('ServerAccessRevoked', (payload: unknown) => {
    const serverId = getServerId(payload);
    if (serverId && !lifetime.signal.aborted) {
      if (serverId === selectedServer) {
        presenceEpoch++;
        membership.clearPresence();
      }
      membership.accessRevoked(serverId);
    }
  });
  connection.on('ServerResyncRequired', (payload: unknown) => {
    const serverId = getServerId(payload);
    if (active && serverId && serverId === selectedServer) {
      active.pendingResync = serverId;
      refreshPresence();
      return resync(active);
    }
  });
  connection.on('PresenceChanged', (payload: unknown) => {
    if (getServerId(payload) === selectedServer) {
      refreshPresence();
    }
  });
  connection.onclose(() => {
    active?.lifetime.abort();
    active = undefined;
    if (!lifetime.signal.aborted && selectedServer) {
      membership.presenceChanged(selectedServer);
    }
    scheduleRetry();
  });
  const presenceTimer = setInterval(refreshVisiblePresence, 30_000);
  document.addEventListener('visibilitychange', refreshVisiblePresence);
  window.addEventListener('online', refreshVisiblePresence);
  connect();

  return {
    selectServer(serverId): void {
      if (selectedServer !== serverId) {
        selectedServer = serverId;
        presenceEpoch++;
        membership.clearPresence();
        if (active) {
          active.presenceDirty = Boolean(serverId) && active.subscribedServer === serverId;
        }
      }
      if (active) {
        void syncSubscription(active);
      }
    },
    async stop(): Promise<void> {
      active?.lifetime.abort();
      active = undefined;
      lifetime.abort();
      clearTimeout(retryTimer);
      clearInterval(presenceTimer);
      document.removeEventListener('visibilitychange', refreshVisiblePresence);
      window.removeEventListener('online', refreshVisiblePresence);
      membership.clearPresence();
      await connection.stop().catch(() => undefined);
    },
  };
}
