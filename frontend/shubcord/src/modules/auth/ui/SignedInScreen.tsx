import { type ReactElement, useEffect, useRef } from 'react';

import { ChatApp } from '~modules/chat';

import { type RealtimeConnection, startRealtimeConnection } from '../lib/realtime-connection';
import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const signedIn = useAuthStore((state) => state.session !== null);
  const accessToken = useAuthStore((state) => state.session?.accessToken);
  const clearSession = useAuthStore((state) => state.clearSession);
  const disconnected = useRef(Promise.resolve());
  const realtime = useRef<RealtimeConnection | null>(null);
  const connectedToken = useRef<string | undefined>(undefined);

  // One connection per sign-in: a refreshed token renews it without rebuilding the chat binding.
  useEffect(() => {
    let active = true;
    if (signedIn) {
      void disconnected.current.then(() => {
        if (active) {
          connectedToken.current = useAuthStore.getState().session?.accessToken;
          realtime.current = startRealtimeConnection(() => useAuthStore.getState().session);
        }
      });
    }
    return () => {
      active = false;
      if (realtime.current) {
        disconnected.current = realtime.current.stop();
        realtime.current = null;
      }
    };
  }, [signedIn]);

  useEffect(() => {
    if (realtime.current && accessToken && accessToken !== connectedToken.current) {
      connectedToken.current = accessToken;
      realtime.current.renew();
    }
  }, [accessToken]);

  function handleSignOut(): void {
    clearSession();
  }

  return <ChatApp onSignOut={handleSignOut} userName={user?.name ?? undefined} />;
}

export { SignedInScreen };
