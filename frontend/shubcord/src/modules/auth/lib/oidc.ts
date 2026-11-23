import { env } from '~shared/config';

import type { AuthSession } from './auth-storage';
import { decodeJwtPayload } from './auth-storage';
import { createPkcePair, randomUrlSafeString } from './pkce';

export interface AuthConfig {
  authority: string;
  clientId: string;
  projectId: string;
  githubIdpId: string;
}

interface DiscoveryDocument {
  issuer: string;
  authorization_endpoint: string;
  token_endpoint: string;
  end_session_endpoint?: string;
}

interface AuthTransaction {
  state: string;
  nonce: string;
  verifier: string;
  redirectUri: string;
}

interface TokenResponse {
  access_token?: string;
  expires_in?: number;
  refresh_token?: string;
  id_token?: string;
}

interface BuildAuthorizationUrlInput {
  authorizationEndpoint: string;
  clientId: string;
  redirectUri: string;
  state: string;
  nonce: string;
  challenge: string;
  scopes: string[];
}

const DISCOVERY_CACHE_KEY = 'shubcord.auth.discovery';
const TRANSACTION_KEY = 'shubcord.auth.transaction';
const REDIRECT_PATH = '/auth/callback';

let discoveryCache: { authority: string; document: DiscoveryDocument } | null = null;

export function getAuthConfig(): AuthConfig {
  const config: AuthConfig = {
    authority: env.AUTH_AUTHORITY.replace(/\/+$/, ''),
    clientId: env.AUTH_CLIENT_ID,
    projectId: env.AUTH_PROJECT_ID,
    githubIdpId: env.AUTH_GITHUB_IDP_ID,
  };

  if (!config.authority || !config.clientId || !config.projectId || !config.githubIdpId) {
    throw new Error('Вход не настроен: не заданы authority, clientId, projectId или githubIdpId.');
  }

  return config;
}

export function isAuthConfigured(): boolean {
  return Boolean(
    env.AUTH_AUTHORITY && env.AUTH_CLIENT_ID && env.AUTH_PROJECT_ID && env.AUTH_GITHUB_IDP_ID
  );
}

export function buildAuthScopes(config: Pick<AuthConfig, 'projectId' | 'githubIdpId'>): string[] {
  const scopes = ['openid', 'profile', 'email', 'offline_access'];

  if (config.projectId) {
    scopes.push(`urn:zitadel:iam:org:project:id:${config.projectId}:aud`);
  }

  if (config.githubIdpId) {
    scopes.push(`urn:zitadel:iam:org:idp:id:${config.githubIdpId}`);
  }

  return scopes;
}

export function buildAuthorizationUrl(input: BuildAuthorizationUrlInput): string {
  const url = new URL(input.authorizationEndpoint);

  url.searchParams.set('client_id', input.clientId);
  url.searchParams.set('redirect_uri', input.redirectUri);
  url.searchParams.set('response_type', 'code');
  url.searchParams.set('scope', input.scopes.join(' '));
  url.searchParams.set('state', input.state);
  url.searchParams.set('nonce', input.nonce);
  url.searchParams.set('code_challenge', input.challenge);
  url.searchParams.set('code_challenge_method', 'S256');

  return url.toString();
}

async function getDiscovery(authority: string): Promise<DiscoveryDocument> {
  if (discoveryCache?.authority === authority) {
    return discoveryCache.document;
  }

  const stored = sessionStorage.getItem(DISCOVERY_CACHE_KEY);

  if (stored) {
    try {
      const parsed = JSON.parse(stored) as { authority: string; document: DiscoveryDocument };

      if (parsed.authority === authority && parsed.document.authorization_endpoint) {
        discoveryCache = parsed;

        return parsed.document;
      }
    } catch {
      sessionStorage.removeItem(DISCOVERY_CACHE_KEY);
    }
  }

  const response = await fetch(`${authority}/.well-known/openid-configuration`);

  if (!response.ok) {
    throw new Error(`Не удалось получить настройки IdP (${response.status}).`);
  }

  const document = (await response.json()) as DiscoveryDocument;

  discoveryCache = { authority, document };
  sessionStorage.setItem(DISCOVERY_CACHE_KEY, JSON.stringify(discoveryCache));

  return document;
}

function readTransaction(): AuthTransaction {
  const raw = sessionStorage.getItem(TRANSACTION_KEY);

  if (!raw) {
    throw new Error('Сессия входа потеряна. Начните вход заново.');
  }

  try {
    return JSON.parse(raw) as AuthTransaction;
  } catch {
    throw new Error('Сессия входа повреждена. Начните вход заново.');
  }
}

export async function startSignIn(): Promise<void> {
  const config = getAuthConfig();
  const discovery = await getDiscovery(config.authority);
  const { verifier, challenge } = await createPkcePair();
  const state = randomUrlSafeString(24);
  const nonce = randomUrlSafeString(24);
  const redirectUri = `${window.location.origin}${REDIRECT_PATH}`;
  const transaction: AuthTransaction = { state, nonce, verifier, redirectUri };

  sessionStorage.setItem(TRANSACTION_KEY, JSON.stringify(transaction));

  const url = buildAuthorizationUrl({
    authorizationEndpoint: discovery.authorization_endpoint,
    clientId: config.clientId,
    redirectUri,
    state,
    nonce,
    challenge,
    scopes: buildAuthScopes(config),
  });

  window.location.replace(url);
}

export interface ValidateIdTokenOptions {
  authority: string;
  clientId: string;
  nonce?: string;
  previousIdToken?: string;
}

export function validateIdToken(
  idToken: string,
  options: ValidateIdTokenOptions
): Record<string, unknown> {
  const payload = decodeJwtPayload(idToken);

  if (!payload) {
    throw new Error('Не удалось декодировать id_token.');
  }

  if (options.nonce !== undefined && payload.nonce !== options.nonce) {
    throw new Error('Проверка nonce не пройдена. Начните вход заново.');
  }

  if (typeof payload.iss !== 'string' || payload.iss !== options.authority) {
    throw new Error('Проверка issuer не пройдена.');
  }

  const aud = Array.isArray(payload.aud) ? payload.aud : [payload.aud];

  if (!aud.includes(options.clientId)) {
    throw new Error('Проверка audience не пройдена.');
  }

  if (typeof payload.exp !== 'number' || payload.exp * 1000 <= Date.now()) {
    throw new Error('ID token истёк.');
  }

  if (options.previousIdToken) {
    const prevPayload = decodeJwtPayload(options.previousIdToken);

    if (prevPayload) {
      if (typeof prevPayload.sub === 'string' && payload.sub !== prevPayload.sub) {
        throw new Error('Проверка sub не пройдена: субъект токена не совпадает с исходным.');
      }

      if (typeof prevPayload.iss === 'string' && payload.iss !== prevPayload.iss) {
        throw new Error('Проверка issuer не пройдена: эмитент токена не совпадает с исходным.');
      }

      const prevAud = Array.isArray(prevPayload.aud) ? prevPayload.aud : [prevPayload.aud];
      const sameAudience =
        aud.length === prevAud.length &&
        [...aud].sort().every((val, idx) => val === [...prevAud].sort()[idx]);

      if (!sameAudience) {
        throw new Error('Проверка audience не пройдена: аудитория токена не совпадает с исходной.');
      }

      if (
        prevPayload.auth_time !== undefined &&
        payload.auth_time !== undefined &&
        payload.auth_time !== prevPayload.auth_time
      ) {
        throw new Error(
          'Проверка auth_time не пройдена: время аутентификации не совпадает с исходным.'
        );
      }
    }
  }

  return payload;
}

export async function completeSignIn(params: URLSearchParams): Promise<AuthSession> {
  const error = params.get('error');

  if (error) {
    throw new Error(params.get('error_description') ?? error);
  }

  const code = params.get('code');
  const state = params.get('state');

  if (!code || !state) {
    throw new Error('IdP вернул неполный ответ.');
  }

  const transaction = readTransaction();

  if (transaction.state !== state) {
    throw new Error('Проверка state не пройдена. Начните вход заново.');
  }

  sessionStorage.removeItem(TRANSACTION_KEY);

  const config = getAuthConfig();
  const discovery = await getDiscovery(config.authority);
  const body = new URLSearchParams({
    grant_type: 'authorization_code',
    code,
    redirect_uri: transaction.redirectUri,
    client_id: config.clientId,
    code_verifier: transaction.verifier,
  });

  const response = await fetch(discovery.token_endpoint, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
  });

  if (!response.ok) {
    throw new Error(`IdP не выдал токены (${response.status}).`);
  }

  const tokens = (await response.json()) as TokenResponse;

  if (!tokens.access_token || typeof tokens.expires_in !== 'number') {
    throw new Error('IdP вернул неполный набор токенов.');
  }

  if (!tokens.id_token) {
    throw new Error('IdP не вернул id_token.');
  }

  validateIdToken(tokens.id_token, {
    authority: config.authority,
    clientId: config.clientId,
    nonce: transaction.nonce,
  });

  return {
    accessToken: tokens.access_token,
    refreshToken: tokens.refresh_token,
    idToken: tokens.id_token,
    expiresAt: Date.now() + tokens.expires_in * 1000,
  };
}

export async function refreshSession(session: AuthSession): Promise<AuthSession> {
  if (!session.refreshToken) {
    return session;
  }

  const config = getAuthConfig();
  const discovery = await getDiscovery(config.authority);
  const body = new URLSearchParams({
    grant_type: 'refresh_token',
    refresh_token: session.refreshToken,
    client_id: config.clientId,
  });

  const response = await fetch(discovery.token_endpoint, {
    method: 'POST',
    headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
    body,
  });

  if (!response.ok) {
    throw new Error(`IdP не обновил токены (${response.status}).`);
  }

  const tokens = (await response.json()) as TokenResponse;

  if (!tokens.access_token || typeof tokens.expires_in !== 'number') {
    throw new Error('IdP вернул неполный набор токенов.');
  }

  if (tokens.id_token) {
    validateIdToken(tokens.id_token, {
      authority: config.authority,
      clientId: config.clientId,
      previousIdToken: session.idToken,
    });
  }

  return {
    accessToken: tokens.access_token,
    refreshToken: tokens.refresh_token ?? session.refreshToken,
    idToken: tokens.id_token ?? session.idToken,
    expiresAt: Date.now() + tokens.expires_in * 1000,
  };
}
