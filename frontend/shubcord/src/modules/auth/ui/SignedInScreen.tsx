import { type ReactElement, useEffect, useRef } from 'react';

import { ChatApp } from '~modules/chat';

import { startRealtimeConnection } from '../lib/realtime-connection';
import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const session = useAuthStore((state) => state.session);
  const clearSession = useAuthStore((state) => state.clearSession);
  const disconnected = useRef(Promise.resolve());

  useEffect(() => {
    let active = true;
    let stop: (() => Promise<void>) | undefined;
    if (session) {
      void disconnected.current.then(() => {
        if (active) {
          stop = startRealtimeConnection(session);
        }
      });
    }
    return () => {
      active = false;
      if (stop) {
        disconnected.current = stop();
      }
    };
  }, [session]);

  function handleSignOut(): void {
    clearSession();
  }

  return <ChatApp onSignOut={handleSignOut} userName={user?.name ?? undefined} />;
}

export { SignedInScreen };
