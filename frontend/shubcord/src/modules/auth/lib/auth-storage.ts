export interface AuthSession {
  accessToken: string;
  refreshToken?: string;
  idToken?: string;
  expiresAt: number;
}

export interface AuthUser {
  id: string;
  name: string;
  username?: string;
  email?: string;
  picture?: string;
}

const STORAGE_KEY = 'shubcord.auth.session';

function sessionStorageKey(): string {
  try {
    const authority =
      (typeof window !== 'undefined' && window.SHUBCORD_CONFIG?.authority) ||
      (import.meta.env.VITE_APP_AUTH_AUTHORITY as string | undefined) ||
      '';
    const clientId =
      (typeof window !== 'undefined' && window.SHUBCORD_CONFIG?.clientId) ||
      (import.meta.env.VITE_APP_AUTH_CLIENT_ID as string | undefined) ||
      '';

    if (authority || clientId) {
      return `${STORAGE_KEY}.${authority}.${clientId}`;
    }
  } catch {
    /* fallback to default key */
  }

  return STORAGE_KEY;
}

function decodeBase64Url(value: string): string {
  const base64 = value.replace(/-/g, '+').replace(/_/g, '/');
  const padded = base64.padEnd(Math.ceil(base64.length / 4) * 4, '=');
  const binary = atob(padded);
  const bytes = Uint8Array.from(binary, (char) => char.charCodeAt(0));

  return new TextDecoder().decode(bytes);
}

export function decodeJwtPayload(token?: string): Record<string, unknown> | null {
  if (!token) {
    return null;
  }

  const payload = token.split('.')[1];

  if (!payload) {
    return null;
  }

  try {
    return JSON.parse(decodeBase64Url(payload)) as Record<string, unknown>;
  } catch {
    return null;
  }
}

export function userFromIdToken(idToken?: string): AuthUser | null {
  const payload = decodeJwtPayload(idToken);

  if (!payload) {
    return null;
  }

  const id = typeof payload.sub === 'string' ? payload.sub : '';

  if (!id) {
    return null;
  }

  const name =
    (typeof payload.name === 'string' && payload.name.trim()) ||
    (typeof payload.nickname === 'string' && payload.nickname.trim()) ||
    (typeof payload.preferred_username === 'string' && payload.preferred_username.trim()) ||
    'Пользователь';

  return {
    id,
    name,
    username:
      typeof payload.preferred_username === 'string' ? payload.preferred_username : undefined,
    email: typeof payload.email === 'string' ? payload.email : undefined,
    picture: typeof payload.picture === 'string' ? payload.picture : undefined,
  };
}

export function loadSession(): AuthSession | null {
  try {
    const key = sessionStorageKey();
    const raw = localStorage.getItem(key);

    if (!raw) {
      return null;
    }

    const session = JSON.parse(raw) as Partial<AuthSession>;

    if (typeof session.accessToken !== 'string' || typeof session.expiresAt !== 'number') {
      return null;
    }

    return {
      accessToken: session.accessToken,
      refreshToken: session.refreshToken,
      idToken: session.idToken,
      expiresAt: session.expiresAt,
    };
  } catch {
    return null;
  }
}

export function saveSession(session: AuthSession): void {
  localStorage.setItem(sessionStorageKey(), JSON.stringify(session));
}

export function clearStoredSession(): void {
  localStorage.removeItem(sessionStorageKey());
}
