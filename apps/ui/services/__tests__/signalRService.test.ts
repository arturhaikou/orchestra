import { beforeEach, describe, expect, it, vi } from 'vitest';

const mockHub = vi.hoisted(() => {
  const state = { value: 'Disconnected' };
  const eventHandlers = new Map<string, Set<(event: unknown) => void>>();
  const lifecycleHandlers: {
    reconnecting?: (error?: Error) => void;
    reconnected?: (connectionId?: string) => void | Promise<void>;
    close?: (error?: Error) => void;
  } = {};
  const urlOptions: { value: Record<string, unknown> | null } = { value: null };

  const connection = {
    get state() {
      return state.value;
    },
    start: vi.fn(async () => {
      state.value = 'Connected';
    }),
    stop: vi.fn(async () => {
      state.value = 'Disconnected';
    }),
    invoke: vi.fn(async () => {}),
    on: vi.fn((eventName: string, handler: (event: unknown) => void) => {
      const handlers = eventHandlers.get(eventName) ?? new Set();
      handlers.add(handler);
      eventHandlers.set(eventName, handlers);
    }),
    off: vi.fn(),
    onreconnecting: vi.fn((handler: (error?: Error) => void) => {
      lifecycleHandlers.reconnecting = handler;
    }),
    onreconnected: vi.fn((handler: (connectionId?: string) => void | Promise<void>) => {
      lifecycleHandlers.reconnected = handler;
    }),
    onclose: vi.fn((handler: (error?: Error) => void) => {
      lifecycleHandlers.close = handler;
    }),
  };

  return { state, eventHandlers, lifecycleHandlers, connection, urlOptions };
});

vi.mock('@microsoft/signalr', () => ({
  HubConnectionBuilder: class {
    withUrl(_url: string, options: Record<string, unknown>) {
      mockHub.urlOptions.value = options;
      return this;
    }

    withAutomaticReconnect() {
      return this;
    }

    build() {
      return mockHub.connection;
    }
  },
  HubConnectionState: {
    Connected: 'Connected',
    Connecting: 'Connecting',
    Disconnected: 'Disconnected',
    Reconnecting: 'Reconnecting',
  },
}));

vi.mock('../authService', () => ({
  getToken: () => 'test-token',
}));

const exhaustStartupRetries = async (promise: Promise<void>, error: string): Promise<void> => {
  const rejection = expect(promise).rejects.toThrow(error);
  await vi.advanceTimersByTimeAsync(7000);
  await rejection;
};

describe('signalRService', () => {
  beforeEach(() => {
    vi.unstubAllEnvs();
    vi.restoreAllMocks();
    vi.useRealTimers();
    vi.resetModules();
    mockHub.state.value = 'Disconnected';
    mockHub.urlOptions.value = null;
    mockHub.eventHandlers.clear();
    mockHub.lifecycleHandlers.reconnecting = undefined;
    mockHub.lifecycleHandlers.reconnected = undefined;
    mockHub.lifecycleHandlers.close = undefined;
    vi.clearAllMocks();
    mockHub.connection.start.mockImplementation(async () => {
      mockHub.state.value = 'Connected';
    });
    mockHub.connection.stop.mockImplementation(async () => {
      mockHub.state.value = 'Disconnected';
    });
    mockHub.connection.invoke.mockImplementation(async () => {});
  });

  it('keeps listeners registered before connect and reports ready after joining groups', async () => {
    const signalR = await import('../signalRService');
    const onCreated = vi.fn();
    const onReady = vi.fn(() => {
      expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinWorkspaceGroup', 'workspace-1');
      expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinUserGroup');
    });
    const unsubscribe = signalR.onJobCreated(onCreated);
    const unsubscribeReady = signalR.onConnectionReady(onReady);

    await signalR.connect('workspace-1');

    expect(mockHub.urlOptions.value).toMatchObject({ withCredentials: false });
    expect(onReady).toHaveBeenCalledOnce();
    mockHub.eventHandlers.get('JobCreated')?.forEach(handler => handler({ jobId: 'job-1' }));
    expect(onCreated).toHaveBeenCalledWith({ jobId: 'job-1' });

    await signalR.switchWorkspace('workspace-1', 'workspace-2');
    mockHub.state.value = 'Reconnecting';
    mockHub.lifecycleHandlers.reconnecting?.();
    mockHub.state.value = 'Connected';
    await mockHub.lifecycleHandlers.reconnected?.();
    expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinWorkspaceGroup', 'workspace-2');
    expect(onReady).toHaveBeenCalledTimes(3);

    const lateSubscriber = vi.fn();
    const unsubscribeLateSubscriber = signalR.onConnectionReady(lateSubscriber);
    expect(lateSubscriber).toHaveBeenCalledOnce();

    unsubscribe();
    unsubscribeReady();
    unsubscribeLateSubscriber();
    await signalR.disconnect('workspace-2');
  });

  it('enables credentials when configured for cookie-based affinity', async () => {
    vi.stubEnv('VITE_SIGNALR_WITH_CREDENTIALS', 'true');
    const signalR = await import('../signalRService');

    await signalR.connect('workspace-1');

    expect(mockHub.urlOptions.value).toMatchObject({ withCredentials: true });
    await signalR.disconnect('workspace-1');
  });

  it('keeps retrying after startup retries are exhausted and recovers when the hub returns', async () => {
    vi.useFakeTimers();
    vi.spyOn(Math, 'random').mockReturnValue(0);
    vi.spyOn(console, 'error').mockImplementation(() => {});
    const signalR = await import('../signalRService');
    const onReady = vi.fn();
    let startCount = 0;
    mockHub.connection.start.mockImplementation(async () => {
      startCount += 1;
      if (startCount <= 6) throw new Error('hub unavailable');
      mockHub.state.value = 'Connected';
    });
    signalR.onConnectionReady(onReady);

    await exhaustStartupRetries(signalR.connect('workspace-1'), 'hub unavailable');

    expect(startCount).toBe(3);
    expect(signalR.getConnectionStatus()).toBe('reconnecting');
    await vi.advanceTimersByTimeAsync(8000);

    expect(startCount).toBe(6);
    expect(signalR.getConnectionStatus()).toBe('reconnecting');
    await vi.advanceTimersByTimeAsync(2000);

    expect(startCount).toBe(7);
    expect(signalR.getConnectionStatus()).toBe('connected');
    expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinWorkspaceGroup', 'workspace-1');
    expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinUserGroup');
    expect(onReady).toHaveBeenCalledOnce();
    const joinUserGroupCallIndex = mockHub.connection.invoke.mock.calls
      .map(([method]) => method)
      .lastIndexOf('JoinUserGroup');
    expect(onReady.mock.invocationCallOrder[0]).toBeGreaterThan(
      mockHub.connection.invoke.mock.invocationCallOrder[joinUserGroupCallIndex],
    );
    expect(vi.getTimerCount()).toBe(0);

    await signalR.disconnect('workspace-1');
  });

  it('retries after automatic reconnect closes the connection', async () => {
    vi.useFakeTimers();
    vi.spyOn(Math, 'random').mockReturnValue(0);
    const signalR = await import('../signalRService');

    await signalR.connect('workspace-1');
    mockHub.state.value = 'Disconnected';
    mockHub.lifecycleHandlers.close?.();

    expect(signalR.getConnectionStatus()).toBe('reconnecting');
    await vi.advanceTimersByTimeAsync(1000);

    expect(mockHub.connection.start).toHaveBeenCalledTimes(2);
    expect(signalR.getConnectionStatus()).toBe('connected');
    await signalR.disconnect('workspace-1');
  });

  it('cancels scheduled retries when the connection is explicitly disconnected', async () => {
    vi.useFakeTimers();
    vi.spyOn(Math, 'random').mockReturnValue(0);
    vi.spyOn(console, 'error').mockImplementation(() => {});
    const signalR = await import('../signalRService');
    mockHub.connection.start.mockRejectedValue(new Error('hub unavailable'));

    await exhaustStartupRetries(signalR.connect('workspace-1'), 'hub unavailable');
    expect(vi.getTimerCount()).toBe(1);

    await signalR.disconnect('workspace-1');
    await vi.advanceTimersByTimeAsync(60000);

    expect(vi.getTimerCount()).toBe(0);
    expect(mockHub.connection.start).toHaveBeenCalledTimes(3);
    expect(signalR.getConnectionStatus()).toBe('disconnected');
  });

  it('cancels an in-progress startup retry delay when disconnected', async () => {
    vi.useFakeTimers();
    const signalR = await import('../signalRService');
    mockHub.connection.start.mockRejectedValue(new Error('hub unavailable'));

    const connectionAttempt = signalR.connect('workspace-1');
    await vi.advanceTimersByTimeAsync(0);
    expect(mockHub.connection.start).toHaveBeenCalledOnce();

    await signalR.disconnect('workspace-1');
    await connectionAttempt;
    await vi.advanceTimersByTimeAsync(60000);

    expect(mockHub.connection.start).toHaveBeenCalledOnce();
    expect(vi.getTimerCount()).toBe(0);
    expect(signalR.getConnectionStatus()).toBe('disconnected');
  });

  it('cancels the old workspace retry when switching to another workspace', async () => {
    vi.useFakeTimers();
    vi.spyOn(Math, 'random').mockReturnValue(0);
    vi.spyOn(console, 'error').mockImplementation(() => {});
    const signalR = await import('../signalRService');
    let startCount = 0;
    mockHub.connection.start.mockImplementation(async () => {
      startCount += 1;
      if (startCount <= 3) throw new Error('hub unavailable');
      mockHub.state.value = 'Connected';
    });

    await exhaustStartupRetries(signalR.connect('workspace-1'), 'hub unavailable');
    await signalR.switchWorkspace('workspace-1', 'workspace-2');
    await vi.advanceTimersByTimeAsync(60000);

    expect(startCount).toBe(4);
    expect(vi.getTimerCount()).toBe(0);
    expect(mockHub.connection.invoke).toHaveBeenCalledWith('JoinWorkspaceGroup', 'workspace-2');
    expect(mockHub.connection.invoke).not.toHaveBeenCalledWith('JoinWorkspaceGroup', 'workspace-1');
    expect(signalR.getConnectionStatus()).toBe('connected');
    await signalR.disconnect('workspace-2');
  });
});
