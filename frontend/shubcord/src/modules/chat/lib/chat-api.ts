import { useAuthStore } from '~modules/auth';

export interface ApiServerResponse {
  id: string;
  name: string;
  ownerId: string;
  defaultChannelId?: string;
  defaultChannelName?: string;
  channels?: ApiChannel[];
}

export interface ApiChannel {
  id: string;
  name: string;
}

export interface ApiMessageResponse {
  id: string;
  authorId: string;
  authorDisplayName?: string;
  body: string | null;
  createdAt: string;
  editedAt?: string | null;
  deletedAt?: string | null;
  revision: number;
}

export interface ApiMember {
  userId: string;
  displayName: string;
}

export interface ApiJournalEntry {
  id: string;
  type: string;
  actorId: string;
  actorDisplayName: string | null;
  occurredAt: string;
  channelName: string | null;
}

interface ApiPage<T> {
  items: T[];
}

export class ChatApiError extends Error {
  constructor(readonly status: number) {
    super(`Chat API returned ${status}`);
  }
}

async function request(path: string, options?: RequestInit): Promise<Response> {
  const token = useAuthStore.getState().session?.accessToken;
  const base = (import.meta.env.VITE_APP_API_URL || '').replace(/\/+$/, '');
  const headers = new Headers(options?.headers);
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }
  if (options?.body) {
    headers.set('Content-Type', 'application/json');
  }
  const response = await fetch(`${base}/api/v1${path}`, { ...options, headers, cache: 'no-store' });
  if (!response.ok) {
    throw new ChatApiError(response.status);
  }
  return response;
}

async function json<T>(path: string, options?: RequestInit): Promise<T> {
  return (await request(path, options)).json();
}

function messagesPath(serverId: string, channelId: string): string {
  return `/servers/${serverId}/channels/${channelId}/messages`;
}

export function apiGetMe(signal: AbortSignal): Promise<{ id: string; displayName: string }> {
  return json('/me', { signal });
}

export function apiGetServers(signal: AbortSignal): Promise<ApiServerResponse[]> {
  return json('/servers', { signal });
}

export function apiGetMembers(serverId: string, signal: AbortSignal): Promise<ApiMember[]> {
  return json(`/servers/${serverId}/members`, { signal });
}

export async function apiGetJournal(
  serverId: string,
  signal: AbortSignal
): Promise<ApiJournalEntry[]> {
  return (await json<ApiPage<ApiJournalEntry>>(`/servers/${serverId}/journal`, { signal })).items;
}

export async function apiGetMessages(
  serverId: string,
  channelId: string,
  signal: AbortSignal
): Promise<ApiMessageResponse[]> {
  return (await json<ApiPage<ApiMessageResponse>>(messagesPath(serverId, channelId), { signal }))
    .items;
}

export function apiCreateServer(name: string): Promise<ApiServerResponse> {
  return json('/servers', { method: 'POST', body: JSON.stringify({ name }) });
}

export function apiCreateChannel(serverId: string, name: string): Promise<ApiChannel> {
  return json(`/servers/${serverId}/channels`, { method: 'POST', body: JSON.stringify({ name }) });
}

export function apiCreateInvite(serverId: string): Promise<{ code: string }> {
  return json(`/servers/${serverId}/invites`, { method: 'POST' });
}

export function apiJoinServer(code: string): Promise<{ serverId: string }> {
  return json('/invites/join', { method: 'POST', body: JSON.stringify({ code }) });
}

export async function apiLeaveServer(serverId: string): Promise<void> {
  await request(`/servers/${serverId}/members/me`, { method: 'DELETE' });
}

export async function apiSendMessage(
  serverId: string,
  channelId: string,
  body: string,
  idempotencyKey: string = crypto.randomUUID()
): Promise<void> {
  await request(messagesPath(serverId, channelId), {
    headers: { 'Idempotency-Key': idempotencyKey },
    method: 'POST',
    body: JSON.stringify({ body }),
  });
}

export async function apiEditMessage(
  serverId: string,
  channelId: string,
  messageId: string,
  body: string,
  expectedRevision: number
): Promise<void> {
  await request(`${messagesPath(serverId, channelId)}/${messageId}`, {
    method: 'PATCH',
    body: JSON.stringify({ body, expectedRevision }),
  });
}

export async function apiDeleteMessage(
  serverId: string,
  channelId: string,
  messageId: string,
  expectedRevision: number
): Promise<void> {
  await request(
    `${messagesPath(serverId, channelId)}/${messageId}?expectedRevision=${expectedRevision}`,
    { method: 'DELETE' }
  );
}
