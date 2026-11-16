import { beforeEach, describe, expect, it, vi } from 'vitest';

import type { AuthSession } from '../lib/auth-storage';
import { clearStoredSession } from '../lib/auth-storage';
import { refreshSession } from '../lib/oidc';
import { clearRefreshTimer, performRefresh, useAuthStore } from './auth-store';

vi.mock('../lib/oidc', () => ({
  refreshSession: vi.fn(),
}));

describe('useAuthStore session refresh and race conditions', () => {
  beforeEach(() => {
    clearRefreshTimer();
    clearStoredSession();
    useAuthStore.getState().clearSession();
    vi.clearAllMocks();
  });

  it('does not restore a cleared session if user logged out during refresh', async () => {
    const initialSession: AuthSession = {
      accessToken: 'old-access',
      refreshToken: 'refresh-token-1',
      idToken: 'id-1',
      expiresAt: Date.now() - 1000,
    };

    useAuthStore.getState().setSession(initialSession);

    let resolveRefresh!: (session: AuthSession) => void;
    const refreshPromise = new Promise<AuthSession>((resolve) => {
      resolveRefresh = resolve;
    });

    vi.mocked(refreshSession).mockReturnValue(refreshPromise);

    const refreshAction = performRefresh(initialSession);

    // User clicks logout while refresh is in flight
    useAuthStore.getState().clearSession();
    expect(useAuthStore.getState().status).toBe('anonymous');
    expect(useAuthStore.getState().session).toBeNull();

    // Now delayed IdP response arrives
    resolveRefresh({
      accessToken: 'new-access',
      refreshToken: 'refresh-token-1',
      idToken: 'id-1',
      expiresAt: Date.now() + 3600_000,
    });

    await refreshAction;

    // Session must remain cleared
    expect(useAuthStore.getState().status).toBe('anonymous');
    expect(useAuthStore.getState().session).toBeNull();
  });

  it('applies updated session if user is still logged in with the same session', async () => {
    const initialSession: AuthSession = {
      accessToken: 'old-access',
      refreshToken: 'refresh-token-1',
      idToken: 'id-1',
      expiresAt: Date.now() - 1000,
    };

    useAuthStore.getState().setSession(initialSession);

    const updatedSession: AuthSession = {
      accessToken: 'new-access',
      refreshToken: 'refresh-token-1',
      idToken: 'id-1',
      expiresAt: Date.now() + 3600_000,
    };

    vi.mocked(refreshSession).mockResolvedValue(updatedSession);

    await performRefresh(initialSession);

    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().session?.accessToken).toBe('new-access');
  });

  it('clears session when refresh fails for active session', async () => {
    const initialSession: AuthSession = {
      accessToken: 'old-access',
      refreshToken: 'refresh-token-1',
      idToken: 'id-1',
      expiresAt: Date.now() - 1000,
    };

    useAuthStore.getState().setSession(initialSession);

    vi.mocked(refreshSession).mockRejectedValue(new Error('Revoked token'));

    await performRefresh(initialSession);

    expect(useAuthStore.getState().status).toBe('anonymous');
    expect(useAuthStore.getState().session).toBeNull();
  });
});
