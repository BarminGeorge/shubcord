import { type ReactElement, useCallback, useEffect, useRef } from 'react';

import { ChatApp, useChatStore } from '~modules/chat';

import { startRealtimeConnection } from '../lib/realtime-connection';
import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const session = useAuthStore((state) => state.session);
  const clearSession = useAuthStore((state) => state.clearSession);
  const disconnected = useRef(Promise.resolve());
  const realtime = useRef<ReturnType<typeof startRealtimeConnection> | undefined>(undefined);
  const selectedServer = useRef('');

  const handleServerChange = useCallback((serverId: string): void => {
    selectedServer.current = serverId;
    realtime.current?.selectServer(serverId);
  }, []);

  useEffect(() => {
    let active = true;
    if (session) {
      void disconnected.current.then(() => {
        if (active) {
          const { revokeServer, resyncServer } = useChatStore.getState();
          const connection = startRealtimeConnection(session, {
            accessRevoked: revokeServer,
            resyncRequired: resyncServer,
            presenceChanged: (serverId, onlineUserIds) => {
              const { curServerId, presence } = useChatStore.getState();
              if (serverId === curServerId) {
                if (onlineUserIds) {
                  useChatStore.setState({ presence: { serverId, onlineUserIds, stale: false } });
                } else if (presence?.serverId === serverId) {
                  useChatStore.setState({ presence: { ...presence, stale: true } });
                }
              }
            },
            clearPresence: () => useChatStore.setState({ presence: null }),
          });
          realtime.current = connection;
          connection.selectServer(selectedServer.current);
        }
      });
    }
    return () => {
      active = false;
      if (realtime.current) {
        disconnected.current = realtime.current.stop();
        realtime.current = undefined;
      }
    };
  }, [session]);

  function handleSignOut(): void {
    clearSession();
  }

  return (
    <ChatApp
      onServerChange={handleServerChange}
      onSignOut={handleSignOut}
      userName={user?.name ?? undefined}
    />
  );
}

export { SignedInScreen };
