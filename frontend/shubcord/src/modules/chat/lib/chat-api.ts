import { useAuthStore } from '~modules/auth';

export interface ApiServerResponse {
  id: string;
  name: string;
  ownerId?: string;
  createdAt?: string;
  defaultChannelId?: string;
  defaultChannelName?: string;
  channels?: Array<{ id: string; name: string }>;
}

export interface ApiMessageResponse {
  id: string;
  serverId: string;
  channelId: string;
  authorId: string;
  body: string;
  createdAt: string;
  revision: number;
}

interface ApiMessagesPage {
  items: ApiMessageResponse[];
  nextCursor: string | null;
  hasMore: boolean;
}

function getBaseUrl(): string {
  const envUrl = (
    typeof import.meta !== 'undefined' && import.meta.env ? import.meta.env.VITE_APP_API_URL : ''
  ) as string | undefined;

  return envUrl ? envUrl.replace(/\/+$/, '') : '';
}

function getAuthHeaders(): HeadersInit {
  const session = useAuthStore.getState().session;
  const user = useAuthStore.getState().user;
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
  };

  if (session?.accessToken) {
    headers.Authorization = `Bearer ${session.accessToken}`;
  }

  if (user?.id) {
    headers['X-User-Id'] = user.id;
  }

  return headers;
}

export async function apiGetCurrentUserId(signal: AbortSignal): Promise<string | undefined> {
  const response = await fetch(`${getBaseUrl()}/api/v1/me`, { headers: getAuthHeaders(), signal });
  if (response.ok) {
    const profile: unknown = await response.json();
    if (
      profile &&
      typeof profile === 'object' &&
      'id' in profile &&
      typeof profile.id === 'string'
    ) {
      return profile.id;
    }
  }
}

export async function apiGetServerMemberNames(
  serverId: string,
  signal: AbortSignal
): Promise<Record<string, string>> {
  const response = await fetch(`${getBaseUrl()}/api/v1/servers/${serverId}/members`, {
    headers: getAuthHeaders(),
    signal,
  });
  if (!response.ok) {
    throw new Error('Failed to fetch server members.');
  }

  const members: Array<{ userId: string; displayName: string }> = await response.json();
  return Object.fromEntries(members.map(({ userId, displayName }) => [userId, displayName]));
}

export async function apiCreateServer(name: string): Promise<ApiServerResponse> {
  const base = getBaseUrl();
  const res = await fetch(`${base}/api/servers`, {
    method: 'POST',
    headers: getAuthHeaders(),
    body: JSON.stringify({ name }),
  });

  if (!res.ok) {
    throw new Error(`Failed to create server: ${res.statusText}`);
  }

  return res.json() as Promise<ApiServerResponse>;
}

export async function apiGetServers(signal?: AbortSignal): Promise<ApiServerResponse[]> {
  const base = getBaseUrl();
  const res = await fetch(`${base}/api/servers`, {
    method: 'GET',
    signal,
    headers: getAuthHeaders(),
  });

  if (!res.ok) {
    throw new Error(`Failed to fetch servers: ${res.statusText}`);
  }

  return res.json() as Promise<ApiServerResponse[]>;
}

export async function apiSendMessage(
  serverId: string,
  body: string,
  channelId?: string
): Promise<ApiMessageResponse> {
  const base = getBaseUrl();
  const res = await fetch(`${base}/api/servers/${serverId}/messages`, {
    method: 'POST',
    headers: getAuthHeaders(),
    body: JSON.stringify({ body, channelId }),
  });

  if (!res.ok) {
    throw new Error(`Failed to send message: ${res.statusText}`);
  }

  return res.json() as Promise<ApiMessageResponse>;
}

export async function apiGetMessages(
  serverId: string,
  channelId?: string,
  signal?: AbortSignal
): Promise<ApiMessageResponse[]> {
  const base = getBaseUrl();
  const url = channelId
    ? `${base}/api/servers/${serverId}/messages?channelId=${encodeURIComponent(channelId)}`
    : `${base}/api/servers/${serverId}/messages`;

  const res = await fetch(url, {
    method: 'GET',
    signal,
    headers: getAuthHeaders(),
  });

  if (!res.ok) {
    throw new Error(`Failed to fetch messages: ${res.statusText}`);
  }

  const data = (await res.json()) as ApiMessagesPage | ApiMessageResponse[];
  return Array.isArray(data) ? data : data.items;
}
