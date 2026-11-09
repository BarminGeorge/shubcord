import { describe, expect, it } from 'vitest';

import { decodeJwtPayload, userFromIdToken } from './auth-storage';
import { buildAuthScopes, buildAuthorizationUrl } from './oidc';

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
});
