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

export function isExpired(session: AuthSession): boolean {
  return session.expiresAt <= Date.now();
}

function hasUsableSession(session: AuthSession | null): session is AuthSession {
  if (!session) {
    return false;
  }

  return !isExpired(session) || Boolean(session.refreshToken);
}

let refreshTimer: ReturnType<typeof setTimeout> | null = null;

export function clearRefreshTimer(): void {
  if (refreshTimer !== null) {
    clearTimeout(refreshTimer);
    refreshTimer = null;
  }
}

export async function performRefresh(targetSession: AuthSession): Promise<void> {
  const current = useAuthStore.getState().session;

  if (!current || current.refreshToken !== targetSession.refreshToken) {
    return;
  }

  try {
    const updated = await refreshSession(targetSession);
    const nowCurrent = useAuthStore.getState().session;

    if (nowCurrent && nowCurrent.refreshToken === targetSession.refreshToken) {
      useAuthStore.getState().setSession(updated);
    }
  } catch {
    const nowCurrent = useAuthStore.getState().session;

    if (nowCurrent && nowCurrent.refreshToken === targetSession.refreshToken) {
      useAuthStore.getState().clearSession();
    }
  }
}

export function scheduleTokenRefresh(session: AuthSession): void {
  clearRefreshTimer();

  if (!session.refreshToken) {
    return;
  }

  const leadTimeMs = 60_000;
  const delayMs = Math.max(0, session.expiresAt - Date.now() - leadTimeMs);

  refreshTimer = setTimeout(() => {
    refreshTimer = null;
    performRefresh(session).catch(() => {
      /* handled inside performRefresh */
    });
  }, delayMs);
}

const storedSession = loadSession();
const initialSession = hasUsableSession(storedSession) ? storedSession : null;

export function createDemoSession(
  username = 'demo_user',
  displayName = 'Демо Пользователь'
): AuthSession {
  const payload = {
    sub: '11111111-1111-1111-1111-111111111111',
    name: displayName,
    preferred_username: username,
    email: `${username}@shubcord.local`,
  };
  const bytes = new TextEncoder().encode(JSON.stringify(payload));
  let binary = '';
  for (let i = 0; i < bytes.length; i += 1) {
    binary += String.fromCharCode(bytes[i] ?? 0);
  }
  const b64 = btoa(binary).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  const fakeToken = `eyJhbGciOiJub25lIn0.${b64}.demo`;
  return {
    accessToken: fakeToken,
    idToken: fakeToken,
    expiresAt: Date.now() + 24 * 60 * 60 * 1000,
  };
}

export function loginAsDemo(username = 'demo_user', displayName = 'Демо Пользователь'): void {
  useAuthStore.getState().setSession(createDemoSession(username, displayName));
}

export const useAuthStore = create<AuthState>((set) => ({
  status: initialSession ? 'authenticated' : 'anonymous',
  session: initialSession,
  user: initialSession ? userFromIdToken(initialSession.idToken) : null,
  setSession: (session: AuthSession): void => {
    saveSession(session);
    scheduleTokenRefresh(session);
    set({
      status: 'authenticated',
      session,
      user: userFromIdToken(session.idToken),
    });
  },
  clearSession: (): void => {
    clearRefreshTimer();
    clearStoredSession();
    set({ status: 'anonymous', session: null, user: null });
  },
}));

if (initialSession) {
  if (isExpired(initialSession) && initialSession.refreshToken) {
    performRefresh(initialSession).catch(() => {
      /* handled inside performRefresh */
    });
  } else {
    scheduleTokenRefresh(initialSession);
  }
}

if (typeof document !== 'undefined') {
  document.addEventListener('visibilitychange', () => {
    if (document.visibilityState === 'visible') {
      const current = useAuthStore.getState().session;

      if (current && current.refreshToken && isExpired(current)) {
        performRefresh(current).catch(() => {
          /* handled inside performRefresh */
        });
      }
    }
  });
}
