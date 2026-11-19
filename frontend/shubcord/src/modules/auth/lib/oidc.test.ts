import { describe, expect, it } from 'vitest';

import { decodeJwtPayload, userFromIdToken } from './auth-storage';
import { buildAuthScopes, buildAuthorizationUrl, validateIdToken } from './oidc';

function base64Url(value: string): string {
  return btoa(value).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/g, '');
}

function tokenWithPayload(payload: Record<string, unknown>): string {
  return `${base64Url('{"alg":"none"}')}.${base64Url(JSON.stringify(payload))}.signature`;
}

describe('buildAuthScopes', () => {
  it('requests the project audience and a direct redirect to GitHub', () => {
    expect(buildAuthScopes({ projectId: 'project-1', githubIdpId: 'idp-1' })).toEqual([
      'openid',
      'profile',
      'email',
      'offline_access',
      'urn:zitadel:iam:org:project:id:project-1:aud',
      'urn:zitadel:iam:org:idp:id:idp-1',
    ]);
  });

  it('keeps only the base scopes when ids are missing', () => {
    expect(buildAuthScopes({ projectId: '', githubIdpId: '' })).toEqual([
      'openid',
      'profile',
      'email',
      'offline_access',
    ]);
  });
});

describe('buildAuthorizationUrl', () => {
  it('builds an Authorization Code + PKCE request', () => {
    const url = new URL(
      buildAuthorizationUrl({
        authorizationEndpoint: 'http://auth.local/oauth/v2/authorize',
        clientId: 'client-1',
        redirectUri: 'http://app.local/auth/callback',
        state: 'state-1',
        nonce: 'nonce-1',
        challenge: 'challenge-1',
        scopes: ['openid', 'profile'],
      })
    );

    expect(url.searchParams.get('response_type')).toBe('code');
    expect(url.searchParams.get('code_challenge_method')).toBe('S256');
    expect(url.searchParams.get('scope')).toBe('openid profile');
    expect(url.searchParams.get('redirect_uri')).toBe('http://app.local/auth/callback');
  });
});

describe('id token parsing', () => {
  it('reads user data from the token payload', () => {
    const idToken = tokenWithPayload({
      sub: 'user-1',
      name: 'Anya',
      preferred_username: 'anya',
      email: 'anya@example.com',
    });

    expect(decodeJwtPayload(idToken)).toMatchObject({ sub: 'user-1', name: 'Anya' });
    expect(userFromIdToken(idToken)).toEqual({
      id: 'user-1',
      name: 'Anya',
      username: 'anya',
      email: 'anya@example.com',
      picture: undefined,
    });
  });

  it('returns null for a broken token', () => {
    expect(userFromIdToken('not-a-jwt')).toBeNull();
  });

  it('uses the GitHub nickname when the display name is blank', () => {
    const idToken = tokenWithPayload({
      sub: 'user-1',
      name: ' ',
      nickname: 'octocat',
      preferred_username: 'octocat@example.com',
    });

    expect(userFromIdToken(idToken)?.name).toBe('octocat');
  });
});

describe('validateIdToken', () => {
  const authority = 'http://auth.local';
  const clientId = 'client-1';

  it('validates a valid ID token on initial sign in', () => {
    const idToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      nonce: 'nonce-123',
      exp: Math.floor(Date.now() / 1000) + 3600,
      sub: 'user-1',
    });

    const payload = validateIdToken(idToken, { authority, clientId, nonce: 'nonce-123' });

    expect(payload.sub).toBe('user-1');
  });

  it('rejects when nonce does not match', () => {
    const idToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      nonce: 'wrong-nonce',
      exp: Math.floor(Date.now() / 1000) + 3600,
    });

    expect(() =>
      validateIdToken(idToken, { authority, clientId, nonce: 'expected-nonce' })
    ).toThrow('Проверка nonce не пройдена');
  });

  it('rejects when issuer does not match', () => {
    const idToken = tokenWithPayload({
      iss: 'http://evil.com',
      aud: clientId,
      exp: Math.floor(Date.now() / 1000) + 3600,
    });

    expect(() => validateIdToken(idToken, { authority, clientId })).toThrow(
      'Проверка issuer не пройдена'
    );
  });

  it('rejects when audience does not include clientId', () => {
    const idToken = tokenWithPayload({
      iss: authority,
      aud: 'other-client',
      exp: Math.floor(Date.now() / 1000) + 3600,
    });

    expect(() => validateIdToken(idToken, { authority, clientId })).toThrow(
      'Проверка audience не пройдена'
    );
  });

  it('rejects expired ID token', () => {
    const idToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      exp: Math.floor(Date.now() / 1000) - 10,
    });

    expect(() => validateIdToken(idToken, { authority, clientId })).toThrow('ID token истёк');
  });

  it('validates a refreshed ID token matching previous claims', () => {
    const prevIdToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      sub: 'user-1',
      exp: Math.floor(Date.now() / 1000) + 3600,
    });

    const newIdToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      sub: 'user-1',
      exp: Math.floor(Date.now() / 1000) + 7200,
    });

    const payload = validateIdToken(newIdToken, {
      authority,
      clientId,
      previousIdToken: prevIdToken,
    });

    expect(payload.sub).toBe('user-1');
  });

  it('rejects refreshed ID token when sub changes', () => {
    const prevIdToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      sub: 'user-1',
      exp: Math.floor(Date.now() / 1000) + 3600,
    });

    const newIdToken = tokenWithPayload({
      iss: authority,
      aud: clientId,
      sub: 'user-2',
      exp: Math.floor(Date.now() / 1000) + 7200,
    });

    expect(() =>
      validateIdToken(newIdToken, { authority, clientId, previousIdToken: prevIdToken })
    ).toThrow('Проверка sub не пройдена');
  });
});
