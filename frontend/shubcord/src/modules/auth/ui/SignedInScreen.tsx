import { useQueryClient } from '@tanstack/react-query';
import { type ReactElement, useCallback, useEffect, useRef } from 'react';

import { ChatApp, createChatRefresh, useChatStore } from '~modules/chat';

import { startRealtimeConnection } from '../lib/realtime-connection';
import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const queryClient = useQueryClient();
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
    let refresh: ReturnType<typeof createChatRefresh> | undefined;
    let detachIdentity: (() => void) | undefined;
    if (session) {
      void disconnected.current.then(() => {
        if (active) {
          const chat = createChatRefresh(queryClient);
          refresh = chat;
          const connection = startRealtimeConnection(session, {
            connectionChanged: chat.connectionChanged,
            serviceStateChanged: chat.resync,
            brokerEvent: chat.receive,
            accessRevoked: (serverId) => chat.receive('ServerAccessRevoked', { serverId }),
            resyncRequired: (serverId) => {
              chat.receive('ServerResyncRequired', { serverId });
              return Promise.resolve();
            },
            presenceChanged: (serverId, onlineUserIds) => {
              const state = useChatStore.getState();
              if (serverId === state.curServerId) {
                useChatStore.setState({
                  presence: onlineUserIds
                    ? { serverId, onlineUserIds, stale: false }
                    : state.presence && { ...state.presence, stale: true },
                });
                chat.presenceChanged(Boolean(onlineUserIds));
              }
            },
            clearPresence: () => useChatStore.setState({ presence: null }),
            typersChanged: (typers) => useChatStore.setState({ typers }),
          });
          realtime.current = connection;
          const { serverId, channelId } = selectedChannel.current;
          connection.selectChannel(serverId, channelId);
          connection.setOwnUserId(useChatStore.getState().meId);
          detachIdentity = useChatStore.subscribe((state, previous) => {
            if (state.meId !== previous.meId) {
              connection.setOwnUserId(state.meId);
            }
          });
        }
      });
    }
    return () => {
      active = false;
      detachIdentity?.();
      refresh?.dispose();
      if (realtime.current) {
        disconnected.current = realtime.current.stop();
        realtime.current = undefined;
      }
    };
  }, [queryClient, session]);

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
