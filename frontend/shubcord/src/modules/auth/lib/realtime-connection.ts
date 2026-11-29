import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { attachChatRealtime } from '~modules/chat';

import type { AuthSession } from './auth-storage';

export interface RealtimeConnection {
  // Reconnects with the latest session: the socket lifetime is bound to the JWT it was opened with.
  renew: () => void;
  stop: () => Promise<void>;
}

export function startRealtimeConnection(getSession: () => AuthSession | null): RealtimeConnection {
  const lifetime = new AbortController();
  const retryDelays = [1_000, 2_000, 5_000, 10_000];
  const maxRetryDelay = 30_000;
  let retryIndex = 0;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
  let renewing = false;
  const expiresAt = (): number => getSession()?.expiresAt ?? 0;
  const connection = new HubConnectionBuilder()
    .withUrl('/hub', {
      transport: HttpTransportType.WebSockets,
      skipNegotiation: true,
      logMessageContent: false,
      accessTokenFactory: async (): Promise<string> => {
        const session = getSession();
        if (!session) {
          throw new Error('Signed out.');
        }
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
  const chat = attachChatRealtime(connection);

  function scheduleRetry(): void {
    if (lifetime.signal.aborted || retryTimer !== undefined) {
      return;
    }
    const delay = retryDelays[retryIndex] ?? maxRetryDelay;
    if (Date.now() + delay >= expiresAt()) {
      return;
    }
    retryIndex = Math.min(retryIndex + 1, retryDelays.length);
    retryTimer = setTimeout(() => {
      retryTimer = undefined;
      connect();
    }, delay);
  }

  function connect(): void {
    if (lifetime.signal.aborted || Date.now() >= expiresAt()) {
      if (renewing && !lifetime.signal.aborted) {
        chat.disconnected();
      }
      renewing = false;
      return;
    }
    void connection.start().then(
      () => {
        retryIndex = 0;
        if (!lifetime.signal.aborted) {
          if (renewing) {
            chat.resumed();
          } else {
            chat.connected();
          }
        }
        renewing = false;
      },
      () => {
        if (renewing) {
          renewing = false;
          chat.disconnected();
        }
        scheduleRetry();
      }
    );
  }

  connection.onclose(() => {
    if (!lifetime.signal.aborted && !renewing) {
      chat.disconnected();
      scheduleRetry();
    }
  });
  connect();

  return {
    renew: (): void => {
      if (lifetime.signal.aborted) {
        return;
      }
      clearTimeout(retryTimer);
      retryTimer = undefined;
      retryIndex = 0;
      renewing = true;
      void connection
        .stop()
        .catch(() => undefined)
        .then(connect);
    },
    stop: async (): Promise<void> => {
      lifetime.abort();
      chat.dispose();
      clearTimeout(retryTimer);
      await connection.stop().catch(() => undefined);
    },
  };
}
