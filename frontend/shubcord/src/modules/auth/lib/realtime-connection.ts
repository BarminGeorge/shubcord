import { HttpTransportType, HubConnectionBuilder, LogLevel } from '@microsoft/signalr';

import { attachChatRealtime } from '~modules/chat';

import type { AuthSession } from './auth-storage';

export function startRealtimeConnection(session: AuthSession): () => Promise<void> {
  const lifetime = new AbortController();
  const retryDelays = [1_000, 2_000, 5_000, 10_000];
  const maxRetryDelay = 30_000;
  let retryIndex = 0;
  let retryTimer: ReturnType<typeof setTimeout> | undefined;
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
  const chat = attachChatRealtime(connection);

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
        retryIndex = 0;
        if (!lifetime.signal.aborted) {
          chat.connected();
        }
      }, scheduleRetry);
    }
  }

  connection.onclose(() => {
    if (!lifetime.signal.aborted) {
      chat.disconnected();
      scheduleRetry();
    }
  });
  connect();

  return async () => {
    lifetime.abort();
    chat.dispose();
    clearTimeout(retryTimer);
    await connection.stop().catch(() => undefined);
  };
}
