import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useChatStore } from '~modules/chat';

import { refreshSession } from '../lib/oidc';
import { performRefresh, useAuthStore } from '../model/auth-store';
import { SignedInScreen } from './SignedInScreen';

interface ConnectionOptions {
  transport: number;
  skipNegotiation: boolean;
  accessTokenFactory: () => Promise<string>;
}

interface TestConnection {
  start: () => Promise<void>;
  stop: () => Promise<void>;
  on: (event: string, callback: (payload: unknown) => void) => void;
  onclose: (callback: () => void) => void;
  invoke: (method: string, serverId: string, channelId?: string) => Promise<unknown>;
}

const firstServer = '2a252eb5-5c19-4634-8040-90919e105c86';
const secondServer = 'ed55bce3-c27d-4e31-8ac3-c6c0b1165d49';

const signalr = vi.hoisted(() => {
  let options: ConnectionOptions;
  let onClose: () => void;
  const events = new Map<string, (payload: unknown) => void>();
  const tickets: string[] = [];
  const calls: string[] = [];
  return {
    calls,
    emit: (event: string, payload: unknown) => events.get(event)?.(payload),
    on: (event: string, handler: (payload: unknown) => void) => events.set(event, handler),
    tickets,
    getOptions: () => options,
    close: () => onClose(),
    withUrl: vi.fn((_, next: ConnectionOptions) => {
      options = next;
    }),
    start: vi.fn(async () => {
      tickets.push(await options.accessTokenFactory());
    }),
    stop: vi.fn(async () => {
      calls.push('stop');
    }),
    onclose: vi.fn((callback: () => void) => {
      onClose = callback;
    }),
    invoke: vi.fn(
      async (_method: string, _serverId: string, _channelId?: string): Promise<unknown> => undefined
    ),
  };
});

vi.mock('@microsoft/signalr', () => ({
  HttpTransportType: { WebSockets: 1 },
  LogLevel: { None: 6 },
  HubConnectionBuilder: class {
    withUrl = (url: string, options: ConnectionOptions): this => {
      signalr.withUrl(url, options);
      return this;
    };
    configureLogging = (): this => this;
    build = (): TestConnection => ({
      start: signalr.start,
      stop: signalr.stop,
      on: signalr.on,
      onclose: signalr.onclose,
      invoke: signalr.invoke,
    });
  },
}));
vi.mock('../lib/oidc', () => ({ refreshSession: vi.fn() }));
const fetchTicket = vi.fn<typeof fetch>();
const fetchRest = vi.fn<typeof fetch>();

beforeEach(() => {
  vi.useFakeTimers();
  vi.clearAllMocks();
  useChatStore.setState({
    ...useChatStore.getInitialState(),
    servers: [
      {
        id: firstServer,
        name: 'Первый сервер',
        img: null,
        owner: '',
        members: [],
        open: false,
        channels: [],
      },
      {
        id: secondServer,
        name: 'Второй сервер',
        img: null,
        owner: '',
        members: [],
        open: false,
        channels: [],
      },
    ],
  });
  signalr.invoke
    .mockReset()
    .mockImplementation(async (method, serverId) =>
      method === 'SubscribeServer' || method === 'GetPresence'
        ? { serverId, onlineUserIds: [] }
        : undefined
    );
  signalr.calls.length = 0;
  signalr.tickets.length = 0;
  fetchRest.mockReset();
  fetchRest.mockImplementation(async (url) =>
    Response.json(
      url === '/api/v1/me'
        ? { id: 'current-user', displayName: 'Вы' }
        : url === '/api/v1/servers'
          ? useChatStore
              .getState()
              .servers.map((server) => ({ ...server, ownerId: 'current-user' }))
          : String(url).endsWith('/members')
            ? []
            : { items: [] }
    )
  );
  vi.stubGlobal('fetch', (url: RequestInfo | URL, init?: RequestInit) =>
    (url === '/hub/ticket' ? fetchTicket : fetchRest)(url, init)
  );
  fetchTicket.mockImplementation(async (_, init) => {
    signalr.calls.push(new Headers(init?.headers).get('Authorization') ?? '');
    return Response.json({ ticket: `ticket-${fetchTicket.mock.calls.length}` });
  });
});

afterEach(() => {
  cleanup();
  useAuthStore.getState().clearSession();
  vi.unstubAllGlobals();
  vi.useRealTimers();
});

function renderSignedInScreen(): void {
  const client = new QueryClient({
    defaultOptions: { queries: { retry: false, gcTime: Infinity } },
  });
  render(
    <QueryClientProvider client={client}>
      <SignedInScreen />
    </QueryClientProvider>
  );
}

describe('chat realtime connection', () => {
  it('removes access when the connected tab receives a revocation', async () => {
    useChatStore.setState({
      servers: [
        {
          id: firstServer,
          name: 'First',
          img: null,
          owner: '',
          members: [],
          open: true,
          channels: [],
        },
        {
          id: secondServer,
          name: 'Second',
          img: null,
          owner: '',
          members: [],
          open: false,
          channels: [],
        },
      ],
      curServerId: secondServer,
    });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });

    act(() =>
      signalr.emit('ServerAccessRevoked', {
        serverId: firstServer,
        code: 'server.membership_required',
      })
    );

    expect(useChatStore.getState().servers.map(({ id }) => id)).toEqual([secondServer]);
    expect(useChatStore.getState().curServerId).toBe(secondServer);

    act(() =>
      signalr.emit('ServerAccessRevoked', {
        serverId: secondServer,
        code: 'server.membership_required',
      })
    );
    expect(useChatStore.getState().servers).toEqual([]);
    expect(useChatStore.getState().curServerId).toBe('');
  });

  it('rereads the selected server and its open channel after resync', async () => {
    const channelId = '86d416a8-9b04-49c8-a2df-0c389e456b0a';
    const key = `${firstServer}/${channelId}`;
    const channels = [{ id: channelId, name: 'general' }];
    useChatStore.setState({
      servers: [
        {
          id: firstServer,
          name: 'Before',
          img: null,
          owner: '',
          members: [],
          open: true,
          channels,
        },
      ],
      curServerId: firstServer,
      curChannelId: channelId,
      messages: { [key]: [{ id: 'old', u: 'me', t: '', x: 'Stale text', revision: 1 }] },
    });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });
    fetchRest.mockClear();
    fetchRest.mockImplementation(async (url) =>
      Response.json(
        url === '/api/v1/servers'
          ? [{ id: firstServer, name: 'After', channels }]
          : String(url).endsWith('/messages')
            ? {
                items: [
                  {
                    id: 'new',
                    body: 'Fresh text',
                    authorId: 'current-user',
                    createdAt: '2026-11-29T12:00:00Z',
                    revision: 1,
                  },
                ],
              }
            : String(url).endsWith('/members')
              ? []
              : { items: [] }
      )
    );

    await act(async () => {
      signalr.emit('ServerResyncRequired', { serverId: secondServer });
      signalr.emit('ServerResyncRequired', { serverId: firstServer });
    });

    expect(fetchRest.mock.calls.map(([url]) => url)).toEqual(
      expect.arrayContaining([
        '/api/v1/servers',
        `/api/v1/servers/${firstServer}/channels/${channelId}/messages`,
      ])
    );
    expect(screen.getByRole('button', { name: /After/ })).toBeTruthy();
    expect(screen.getByText('Fresh text')).toBeTruthy();
    expect(useChatStore.getState().messages[key]).toMatchObject([{ id: 'new', x: 'Fresh text' }]);
  });

  it('blocks sending on a service outage until presence and REST recover', async () => {
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });
    expect(useChatStore.getState().offline).toBe(false);

    signalr.invoke.mockClear();
    await act(async () => {
      signalr.emit('ServiceStateChanged', { isAvailable: false });
      await vi.advanceTimersByTimeAsync(0);
    });
    expect(useChatStore.getState().offline).toBe(true);
    expect(useChatStore.getState().presence?.stale).toBe(true);
    expect(signalr.invoke).not.toHaveBeenCalled();

    fetchRest.mockClear();
    await act(async () => {
      signalr.emit('ServiceStateChanged', { isAvailable: true });
      await vi.advanceTimersByTimeAsync(0);
    });
    expect(signalr.invoke).toHaveBeenCalledWith('GetPresence', firstServer);
    expect(fetchRest).toHaveBeenCalledWith('/api/v1/servers', expect.anything());
    expect(useChatStore.getState().offline).toBe(false);
  });

  it('switches the tab subscription and restores the selected server after reconnect', async () => {
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();

    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Первый сервер/ }));
      await vi.advanceTimersByTimeAsync(0);
    });
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Второй сервер/ }));
    });
    act(() => signalr.close());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });

    expect(signalr.invoke.mock.calls).toEqual([
      ['SubscribeServer', firstServer],
      ['UnsubscribeServer', firstServer],
      ['SubscribeServer', secondServer],
      ['SubscribeServer', secondServer],
    ]);
  });

  it('shows the initial online count and coalesces presence signals during a read', async () => {
    let finishRead: (snapshot: unknown) => void = () => undefined;
    signalr.invoke
      .mockResolvedValueOnce({ serverId: firstServer, onlineUserIds: ['first'] })
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            finishRead = resolve;
          })
      )
      .mockResolvedValueOnce({
        serverId: firstServer,
        onlineUserIds: ['first', 'second', 'third'],
      });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Первый сервер/ }));
      await vi.advanceTimersByTimeAsync(0);
    });
    expect(screen.getByText('онлайн: 1')).toBeTruthy();

    await act(async () => {
      signalr.emit('PresenceChanged', { serverId: firstServer, userId: 'second', isOnline: true });
      signalr.emit('PresenceChanged', { serverId: firstServer, userId: 'third', isOnline: true });
      signalr.emit('PresenceChanged', { serverId: firstServer, userId: 'fourth', isOnline: true });
      signalr.emit('PresenceChanged', { serverId: secondServer, userId: 'other', isOnline: true });
    });
    expect(signalr.invoke.mock.calls).toEqual([
      ['SubscribeServer', firstServer],
      ['GetPresence', firstServer],
    ]);
    expect(screen.getByText('онлайн: 1')).toBeTruthy();

    await act(async () => {
      finishRead({ serverId: firstServer, onlineUserIds: ['first', 'second'] });
    });
    expect(signalr.invoke.mock.calls).toEqual([
      ['SubscribeServer', firstServer],
      ['GetPresence', firstServer],
      ['GetPresence', firstServer],
    ]);
    expect(screen.getByText('онлайн: 3')).toBeTruthy();
  });

  it('ignores a presence reply after switching servers', async () => {
    let finishRead: (snapshot: unknown) => void = () => undefined;
    signalr.invoke
      .mockResolvedValueOnce({ serverId: firstServer, onlineUserIds: ['first'] })
      .mockImplementationOnce(
        () =>
          new Promise((resolve) => {
            finishRead = resolve;
          })
      )
      .mockResolvedValueOnce(undefined)
      .mockResolvedValueOnce({ serverId: secondServer, onlineUserIds: ['other'] });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Первый сервер/ }));
      await vi.advanceTimersByTimeAsync(0);
    });
    await act(async () => {
      signalr.emit('PresenceChanged', { serverId: firstServer });
      fireEvent.click(screen.getByRole('button', { name: /Второй сервер/ }));
    });
    await act(async () => {
      finishRead({ serverId: firstServer, onlineUserIds: ['first', 'second'] });
    });
    expect(screen.getByText('онлайн: 1')).toBeTruthy();
    expect(screen.queryByText('онлайн: 2')).toBeNull();
  });

  it('sends typing for the composer and shows only current, unexpired signals from other people', async () => {
    const channelId = '86d416a8-9b04-49c8-a2df-0c389e456b0a';
    const nextChannelId = 'd1ba33d3-bfac-4de3-aa8d-fac32e083582';
    const ownId = '4df8f47f-d402-4838-a4fb-347074eff62a';
    const remoteId = '8c47ae1e-b070-4730-8c52-42b999202153';
    const channels = [
      { id: channelId, name: 'general' },
      { id: nextChannelId, name: 'second' },
    ];
    fetchRest.mockImplementation(async (url) =>
      Response.json(
        url === '/api/v1/me'
          ? { id: ownId }
          : url === '/api/v1/servers'
            ? [{ id: firstServer, name: 'Первый сервер', channels }]
            : String(url).endsWith('/members')
              ? [{ userId: remoteId, displayName: 'Анна' }]
              : { items: [] }
      )
    );
    useChatStore.setState({
      curServerId: firstServer,
      curChannelId: channelId,
      servers: useChatStore
        .getState()
        .servers.map((server) =>
          server.id === firstServer ? { ...server, channels, open: true } : server
        ),
    });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });

    const composer = screen.getByRole('textbox', { name: 'Сообщение в #general' });
    fireEvent.change(composer, { target: { value: 'a' } });
    fireEvent.change(composer, { target: { value: 'ab' } });
    expect(signalr.invoke.mock.calls.filter(([method]) => method === 'StartTyping')).toEqual([
      ['StartTyping', firstServer, channelId],
    ]);

    const expiresAt = (milliseconds: number): string =>
      new Date(Date.now() + milliseconds).toISOString();
    const signal = (userId: string, channel: string, expiry: string): void => {
      act(() =>
        signalr.emit('TypingStarted', {
          serverId: firstServer,
          channelId: channel,
          userId,
          expiresAt: expiry,
        })
      );
    };
    signal(ownId, channelId, expiresAt(5_000));
    signal(remoteId, nextChannelId, expiresAt(5_000));
    signal(remoteId, channelId, expiresAt(-1));
    expect(screen.queryByText(/печатает/)).toBeNull();

    signal(remoteId, channelId, expiresAt(5_000));
    signal(remoteId, channelId, expiresAt(2_000));
    await act(async () => {
      await vi.advanceTimersByTimeAsync(10);
    });
    expect(screen.getByText('Анна', { selector: '.typing b' })).toBeTruthy();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(4_989);
    });
    expect(screen.getByText('Анна', { selector: '.typing b' })).toBeTruthy();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1);
    });
    expect(screen.queryByText('Анна', { selector: '.typing b' })).toBeNull();

    signal(remoteId, channelId, expiresAt(5_000));
    fireEvent.click(screen.getByRole('button', { name: /second/ }));
    expect(screen.queryByText('Анна', { selector: '.typing b' })).toBeNull();
  });

  it('reuses the message idempotency key after an ambiguous send failure', async () => {
    const channelId = '86d416a8-9b04-49c8-a2df-0c389e456b0a';
    const keys: (string | null)[] = [];
    fetchRest.mockImplementation(async (url, request) => {
      if (request?.method === 'POST' && String(url).endsWith('/messages')) {
        keys.push(new Headers(request.headers).get('Idempotency-Key'));
        if (keys.length === 1) {
          throw new TypeError('Connection lost before the response');
        }
        return Response.json({ id: 'new-message' });
      }

      return Response.json(
        url === '/api/v1/me'
          ? { id: 'current-user', displayName: 'Вы' }
          : url === '/api/v1/servers'
            ? [
                {
                  id: firstServer,
                  name: 'Сервер',
                  ownerId: 'current-user',
                  channels: [{ id: channelId, name: 'general' }],
                },
              ]
            : String(url).endsWith('/members')
              ? []
              : { items: [] }
      );
    });
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });

    const composer = screen.getByRole('textbox', {
      name: 'Сообщение в #general',
    }) as HTMLTextAreaElement;
    fireEvent.change(composer, { target: { value: 'Черновик' } });
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: 'Отправить' }));
    });
    expect(composer.value).toBe('Черновик');
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: 'Отправить' }));
    });

    expect(keys).toEqual([expect.any(String), keys[0]]);
    expect(composer.value).toBe('');
  });

  it('clears the old subscription when a server change races with a pending subscribe', async () => {
    let completeSubscribe: () => void = () => undefined;
    signalr.invoke.mockImplementationOnce(
      () =>
        new Promise<void>((resolve) => {
          completeSubscribe = resolve;
        })
    );
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();

    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Первый сервер/ }));
      await vi.advanceTimersByTimeAsync(0);
    });
    await act(async () => {
      fireEvent.click(screen.getByRole('button', { name: /Второй сервер/ }));
    });
    expect(signalr.invoke.mock.calls).toEqual([['SubscribeServer', firstServer]]);

    await act(async () => {
      completeSubscribe();
    });
    expect(signalr.invoke.mock.calls).toEqual([
      ['SubscribeServer', firstServer],
      ['UnsubscribeServer', firstServer],
      ['SubscribeServer', secondServer],
    ]);
  });

  it('aborts a pending ticket request on sign-out and does not retry it', async () => {
    const onAbort = vi.fn();
    fetchTicket.mockImplementationOnce(
      (_, init) =>
        new Promise<Response>((_, reject) => {
          init?.signal?.addEventListener(
            'abort',
            () => {
              onAbort();
              reject(new DOMException('Ticket request aborted', 'AbortError'));
            },
            { once: true }
          );
        })
    );
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });
    expect(fetchTicket).toHaveBeenCalledTimes(1);

    act(() => useAuthStore.getState().clearSession());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });

    expect(onAbort).toHaveBeenCalledTimes(1);
    expect(signalr.tickets).toEqual([]);
    expect(fetchTicket).toHaveBeenCalledTimes(1);
  });

  it('obtains a new ticket for initial retries and for each reconnect', async () => {
    fetchTicket.mockResolvedValueOnce(new Response(null, { status: 503 }));
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });

    expect(signalr.withUrl).toHaveBeenCalledWith('/hub', expect.anything());
    expect(signalr.getOptions()).toMatchObject({ transport: 1, skipNegotiation: true });
    expect(fetchTicket).toHaveBeenNthCalledWith(
      1,
      '/hub/ticket',
      expect.objectContaining({
        method: 'POST',
        headers: { Authorization: 'Bearer first' },
      })
    );

    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(signalr.tickets).toEqual(['ticket-2']);
    act(() => signalr.close());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(1_000);
    });
    expect(signalr.tickets).toEqual(['ticket-2', 'ticket-3']);
  });

  it('stops the old connection when the auth store renews and cancels retries on sign-out', async () => {
    const session = {
      accessToken: 'first',
      refreshToken: 'refresh',
      expiresAt: Date.now() + 120_000,
    };
    vi.mocked(refreshSession).mockResolvedValue({ ...session, accessToken: 'renewed' });
    useAuthStore.getState().setSession(session);
    renderSignedInScreen();
    await act(async () => {
      await vi.advanceTimersByTimeAsync(0);
    });

    let finishStop: () => void = () => undefined;
    signalr.stop.mockImplementationOnce(
      () =>
        new Promise<void>((resolve) => {
          signalr.calls.push('stop');
          finishStop = resolve;
        })
    );
    await act(async () => {
      await performRefresh(session);
    });
    expect(fetchTicket).toHaveBeenCalledTimes(1);
    await act(async () => {
      finishStop();
    });
    expect(signalr.tickets).toEqual(['ticket-1', 'ticket-2']);
    expect(signalr.calls).toEqual(['Bearer first', 'stop', 'Bearer renewed']);
    act(() => signalr.close());
    act(() => useAuthStore.getState().clearSession());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(signalr.stop).toHaveBeenCalledTimes(2);
    expect(fetchTicket).toHaveBeenCalledTimes(2);
  });
});
