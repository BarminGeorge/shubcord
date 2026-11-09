import { create } from 'zustand';

import type { AuthSession, AuthUser } from '../lib/auth-storage';
import { clearStoredSession, loadSession, saveSession, userFromIdToken } from '../lib/auth-storage';

export type AuthStatus = 'anonymous' | 'authenticated';

interface AuthState {
  status: AuthStatus;
  session: AuthSession | null;
  user: AuthUser | null;
  setSession: (session: AuthSession) => void;
  clearSession: () => void;
}

function hasUsableSession(session: AuthSession | null): session is AuthSession {
  if (!session) {
    return false;
  }

  return session.expiresAt > Date.now() || Boolean(session.refreshToken);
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
