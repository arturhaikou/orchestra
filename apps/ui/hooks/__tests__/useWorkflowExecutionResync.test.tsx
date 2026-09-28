import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { WorkflowExecutionStatus } from '../../types';
import useWorkflowExecutionResync from '../useWorkflowExecutionResync';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void) | undefined,
}));

vi.mock('../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
}));

let originalVisibilityDescriptor: PropertyDescriptor | undefined;

const setVisibilityState = (state: DocumentVisibilityState) => {
  Object.defineProperty(document, 'visibilityState', { configurable: true, value: state });
};

describe('useWorkflowExecutionResync', () => {
  beforeEach(() => {
    handlers.connectionReady = undefined;
    originalVisibilityDescriptor = Object.getOwnPropertyDescriptor(document, 'visibilityState');
  });

  afterEach(() => {
    vi.useRealTimers();
    vi.restoreAllMocks();
    if (originalVisibilityDescriptor) {
      Object.defineProperty(document, 'visibilityState', originalVisibilityDescriptor);
    } else {
      Reflect.deleteProperty(document, 'visibilityState');
    }
  });

  it('resynchronizes when the tab becomes visible and when the connection is ready', async () => {
    const refresh = vi.fn();
    renderHook(() => useWorkflowExecutionResync({
      status: 'Running',
      enabled: true,
      refresh,
    }));

    setVisibilityState('hidden');
    act(() => document.dispatchEvent(new Event('visibilitychange')));
    expect(refresh).not.toHaveBeenCalled();

    setVisibilityState('visible');
    await act(async () => {
      document.dispatchEvent(new Event('visibilitychange'));
      await Promise.resolve();
      await Promise.resolve();
    });
    await waitFor(() => expect(refresh).toHaveBeenCalledTimes(1));

    await act(async () => {
      handlers.connectionReady?.();
      await Promise.resolve();
      await Promise.resolve();
    });
    await waitFor(() => expect(refresh).toHaveBeenCalledTimes(2));
  });

  it('polls active executions, pauses while hidden, and stops for terminal executions', async () => {
    vi.useFakeTimers();
    const refresh = vi.fn();
    const { rerender } = renderHook(
      ({ status }: { status: WorkflowExecutionStatus }) => useWorkflowExecutionResync({
        status,
        enabled: true,
        refresh,
      }),
      { initialProps: { status: 'Running' as WorkflowExecutionStatus } },
    );

    setVisibilityState('hidden');
    await act(async () => { await vi.advanceTimersByTimeAsync(15_000); });
    expect(refresh).not.toHaveBeenCalled();

    setVisibilityState('visible');
    await act(async () => {
      document.dispatchEvent(new Event('visibilitychange'));
      await Promise.resolve();
      await Promise.resolve();
    });
    expect(refresh).toHaveBeenCalledTimes(1);

    await act(async () => { await vi.advanceTimersByTimeAsync(15_000); });
    expect(refresh).toHaveBeenCalledTimes(2);

    rerender({ status: 'Completed' });
    await act(async () => { await vi.advanceTimersByTimeAsync(30_000); });
    expect(refresh).toHaveBeenCalledTimes(2);
  });

  it('coalesces refresh requests so only one API refresh runs at a time', async () => {
    vi.useFakeTimers();
    let inFlight = 0;
    let maxInFlight = 0;
    const resolvers: Array<() => void> = [];
    const refresh = vi.fn(() => new Promise<void>(resolve => {
      inFlight += 1;
      maxInFlight = Math.max(maxInFlight, inFlight);
      resolvers.push(() => {
        inFlight -= 1;
        resolve();
      });
    }));

    const { unmount } = renderHook(() => useWorkflowExecutionResync({
      status: 'Running',
      enabled: true,
      refresh,
    }));

    await act(async () => { await vi.advanceTimersByTimeAsync(45_000); });
    expect(refresh).toHaveBeenCalledTimes(1);
    expect(maxInFlight).toBe(1);

    await act(async () => {
      resolvers.shift()?.();
      await Promise.resolve();
      await Promise.resolve();
    });
    expect(refresh).toHaveBeenCalledTimes(2);
    expect(maxInFlight).toBe(1);

    unmount();
    resolvers.shift()?.();
  });

  it('discards queued refreshes when unmounted', async () => {
    vi.useFakeTimers();
    const resolvers: Array<() => void> = [];
    const refresh = vi.fn(() => new Promise<void>(resolve => {
      resolvers.push(resolve);
    }));

    const { unmount } = renderHook(() => useWorkflowExecutionResync({
      status: 'Running',
      enabled: true,
      refresh,
    }));

    await act(async () => { await vi.advanceTimersByTimeAsync(30_000); });
    expect(refresh).toHaveBeenCalledTimes(1);

    unmount();
    await act(async () => {
      resolvers.shift()?.();
      await Promise.resolve();
      await Promise.resolve();
    });
    expect(refresh).toHaveBeenCalledTimes(1);
  });
});
