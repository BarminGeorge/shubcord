import type { ReactElement } from 'react';

import { ChatApp } from '~modules/chat';

import { useAuthStore } from '../model/auth-store';

function SignedInScreen(): ReactElement {
  const user = useAuthStore((state) => state.user);
  const clearSession = useAuthStore((state) => state.clearSession);

  function handleSignOut(): void {
    clearSession();
  }

  return <ChatApp onSignOut={handleSignOut} userName={user?.name ?? undefined} />;
}

export { SignedInScreen };
