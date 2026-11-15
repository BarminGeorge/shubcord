import { create } from 'zustand';

import type { AuthSession, AuthUser } from '../lib/auth-storage';
import { clearStoredSession, loadSession, saveSession, userFromIdToken } from '../lib/auth-storage';
import { refreshSession } from '../lib/oidc';

export type AuthStatus = 'anonymous' | 'authenticated';

interface AuthState {
  status: AuthStatus;
  session: AuthSession | null;
  user: AuthUser | null;
  setSession: (session: AuthSession) => void;
  clearSession: () => void;
}

function isExpired(session: AuthSession): boolean {
  return session.expiresAt <= Date.now();
}

function hasUsableSession(session: AuthSession | null): session is AuthSession {
  if (!session) {
    return false;
  }

  return !isExpired(session) || Boolean(session.refreshToken);
}

const storedSession = loadSession();
const initialSession = hasUsableSession(storedSession) ? storedSession : null;

export const useAuthStore = create<AuthState>((set) => ({
  status: initialSession ? 'authenticated' : 'anonymous',
  session: initialSession,
  user: initialSession ? userFromIdToken(initialSession.idToken) : null,
  setSession: (session: AuthSession): void => {
    saveSession(session);
    set({
      status: 'authenticated',
      session,
      user: userFromIdToken(session.idToken),
    });
  },
  clearSession: (): void => {
    clearStoredSession();
    set({ status: 'anonymous', session: null, user: null });
  },
}));

if (initialSession && isExpired(initialSession) && initialSession.refreshToken) {
  refreshSession(initialSession)
    .then((updated) => {
      useAuthStore.getState().setSession(updated);
    })
    .catch(() => {
      useAuthStore.getState().clearSession();
    });
}
