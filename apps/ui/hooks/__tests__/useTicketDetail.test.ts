import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getTicketById } from '../../services/ticketService';
import type { Ticket } from '../../types';
import { useTicketDetail } from '../useTicketDetail';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void) | undefined,
  ticketStatusChanged: undefined as ((event: { workspaceId: string; ticketId: string }) => void) | undefined,
}));

vi.mock('../../services/ticketService', () => ({
  getTicketById: vi.fn(),
}));

vi.mock('../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onTicketStatusChanged: vi.fn((handler: typeof handlers.ticketStatusChanged) => {
    handlers.ticketStatusChanged = handler;
    return vi.fn();
  }),
}));

const makeTicket = (status: string): Ticket => ({
  id: 'ticket-1',
  workspaceId: 'workspace-1',
  source: 'INTERNAL',
  internal: true,
  title: 'Test ticket',
  description: '',
  status: { id: 'status-1', name: status, color: '' },
  priority: null,
  satisfaction: 0,
  comments: [],
});

describe('useTicketDetail', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
    handlers.ticketStatusChanged = undefined;
  });

  it('reloads the authoritative ticket after the SignalR connection is ready', async () => {
    vi.mocked(getTicketById)
      .mockResolvedValueOnce(makeTicket('To Do'))
      .mockResolvedValueOnce(makeTicket('In Progress'));

    const { result } = renderHook(() => useTicketDetail('workspace-1', 'ticket-1'));
    await waitFor(() => expect(result.current.ticket?.status?.name).toBe('To Do'));

    await act(async () => {
      handlers.connectionReady?.();
    });

    await waitFor(() => expect(result.current.ticket?.status?.name).toBe('In Progress'));
    expect(getTicketById).toHaveBeenCalledTimes(2);
  });

  it('ignores ticket status hints from a different workspace', async () => {
    vi.mocked(getTicketById).mockResolvedValue(makeTicket('To Do'));

    renderHook(() => useTicketDetail('workspace-1', 'ticket-1'));
    await waitFor(() => expect(getTicketById).toHaveBeenCalledTimes(1));

    act(() => {
      handlers.ticketStatusChanged?.({ workspaceId: 'workspace-2', ticketId: 'ticket-1' });
    });

    expect(getTicketById).toHaveBeenCalledTimes(1);
  });
});
