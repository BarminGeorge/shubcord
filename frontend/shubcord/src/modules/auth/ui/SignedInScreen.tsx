import { type ReactElement, useCallback, useEffect, useRef } from 'react';

import { ChatApp, apiGetCurrentUserId, useChatStore } from '~modules/chat';

import { startRealtimeConnection } from '../lib/realtime-connection';
import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const session = useAuthStore((state) => state.session);
  const clearSession = useAuthStore((state) => state.clearSession);
  const disconnected = useRef(Promise.resolve());
  const realtime = useRef<ReturnType<typeof startRealtimeConnection> | undefined>(undefined);
  const selectedChannel = useRef({ serverId: '', channelId: '' });

  const handleChannelChange = useCallback((serverId: string, channelId: string): void => {
    selectedChannel.current = { serverId, channelId };
    realtime.current?.selectChannel(serverId, channelId);
  }, []);

  const handleTyping = useCallback((): void => {
    realtime.current?.signalTyping();
  }, []);

  useEffect(() => {
    let active = true;
    const profile = new AbortController();
    if (session) {
      void disconnected.current.then(() => {
        if (active) {
          const { revokeServer, resyncServer, setTypers } = useChatStore.getState();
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
            typersChanged: setTypers,
          });
          realtime.current = connection;
          const { serverId, channelId } = selectedChannel.current;
          connection.selectChannel(serverId, channelId);
          void apiGetCurrentUserId(profile.signal).then(
            (id) => {
              if (active && id) {
                connection.setOwnUserId(id);
              }
            },
            () => undefined
          );
        }
      });
    }
    return () => {
      active = false;
      profile.abort();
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
      onChannelChange={handleChannelChange}
      onTyping={handleTyping}
      onSignOut={handleSignOut}
      userName={user?.name ?? undefined}
    />
  );
}

export { SignedInScreen };
