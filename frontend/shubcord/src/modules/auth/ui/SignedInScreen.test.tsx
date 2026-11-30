import { act, cleanup, fireEvent, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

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
  onclose: (callback: () => void) => void;
  invoke: (method: string, serverId: string) => Promise<void>;
}

const firstServer = '2a252eb5-5c19-4634-8040-90919e105c86';
const secondServer = 'ed55bce3-c27d-4e31-8ac3-c6c0b1165d49';

const signalr = vi.hoisted(() => {
  let options: ConnectionOptions;
  let onClose: () => void;
  const tickets: string[] = [];
  const calls: string[] = [];
  return {
    calls,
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
    invoke: vi.fn(async (_method: string, _serverId: string) => {}),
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
      onclose: signalr.onclose,
      invoke: signalr.invoke,
    });
  },
}));
vi.mock('../lib/oidc', () => ({ refreshSession: vi.fn() }));
vi.mock('~modules/chat', () => ({
  ChatApp: ({ onServerChange }: { onServerChange?: (id: string) => void }) => (
    <>
      <button onClick={() => onServerChange?.(firstServer)}>Первый сервер</button>
      <button onClick={() => onServerChange?.(secondServer)}>Второй сервер</button>
    </>
  ),
}));

const fetchTicket = vi.fn<typeof fetch>();

beforeEach(() => {
  vi.useFakeTimers();
  vi.clearAllMocks();
  signalr.calls.length = 0;
  signalr.tickets.length = 0;
  vi.stubGlobal('fetch', fetchTicket);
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

describe('chat realtime connection', () => {
  it('switches the tab subscription and restores the selected server after reconnect', async () => {
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    render(<SignedInScreen />);

    await act(async () => {
      fireEvent.click(screen.getByText('Первый сервер'));
      await vi.advanceTimersByTimeAsync(0);
    });
    await act(async () => {
      fireEvent.click(screen.getByText('Второй сервер'));
    });
    signalr.close();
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

  it('clears the old subscription when a server change races with a pending subscribe', async () => {
    let completeSubscribe: () => void = () => undefined;
    signalr.invoke.mockImplementationOnce(
      () =>
        new Promise<void>((resolve) => {
          completeSubscribe = resolve;
        })
    );
    useAuthStore.getState().setSession({ accessToken: 'first', expiresAt: Date.now() + 120_000 });
    render(<SignedInScreen />);

    await act(async () => {
      fireEvent.click(screen.getByText('Первый сервер'));
      await vi.advanceTimersByTimeAsync(0);
    });
    await act(async () => {
      fireEvent.click(screen.getByText('Второй сервер'));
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
    render(<SignedInScreen />);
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
    render(<SignedInScreen />);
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
    signalr.close();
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
    render(<SignedInScreen />);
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
    signalr.close();
    act(() => useAuthStore.getState().clearSession());
    await act(async () => {
      await vi.advanceTimersByTimeAsync(30_000);
    });
    expect(signalr.stop).toHaveBeenCalledTimes(2);
    expect(fetchTicket).toHaveBeenCalledTimes(2);
  });
});
