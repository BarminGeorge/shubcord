import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import type { AuthSession } from './auth-storage';

interface ActiveConnection {
  subscribedServer?: string;
  syncing: boolean;
}

interface RealtimeConnection {
  selectServer: (serverId: string) => void;
  stop: () => Promise<void>;
}

export function startRealtimeConnection(session: AuthSession): RealtimeConnection {
  const lifetime = new AbortController();
  const retryDelays = [1_000, 2_000, 5_000, 10_000];
  const maxRetryDelay = 30_000;
  let retryIndex = 0;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let selectedServer = '';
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
          await connection.invoke('SubscribeServer', target);
          socket.subscribedServer = target;
        }
      }
    } catch {
      // A later selection or a new connection can attempt the subscription again.
    } finally {
      socket.syncing = false;
      if (active === socket && target !== selectedServer) {
        void syncSubscription(socket);
      }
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
        active = { syncing: false };
        void syncSubscription(active);
      }, scheduleRetry);
    }
  }

  connection.onclose(() => {
    active = undefined;
    scheduleRetry();
  });
  connect();

  return {
    selectServer(serverId): void {
      selectedServer = serverId;
      if (active) {
        void syncSubscription(active);
      }
    },
    async stop(): Promise<void> {
      active = undefined;
      lifetime.abort();
      clearTimeout(retryTimer);
      await connection.stop().catch(() => undefined);
    },
  };
}
