import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getGlobalPendingApprovals } from '../../services/workflowApprovalService';
import { GlobalWorkflowApprovalEvent } from '../../services/signalRService';
import { useGlobalWorkflowApprovals } from '../useGlobalWorkflowApprovals';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void | Promise<void>) | undefined,
  approvalRequested: undefined as ((event: GlobalWorkflowApprovalEvent) => void) | undefined,
  approvalResolved: undefined as ((event: { approvalRequestId: string }) => void) | undefined,
}));

vi.mock('../../services/workflowApprovalService', () => ({
  getGlobalPendingApprovals: vi.fn(),
}));

vi.mock('../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void | Promise<void>) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onGlobalWorkflowApprovalRequested: vi.fn((handler: (event: GlobalWorkflowApprovalEvent) => void) => {
    handlers.approvalRequested = handler;
    return vi.fn();
  }),
  onGlobalWorkflowApprovalResolved: vi.fn((handler: (event: { approvalRequestId: string }) => void) => {
    handlers.approvalResolved = handler;
    return vi.fn();
  }),
}));

describe('useGlobalWorkflowApprovals', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
    handlers.approvalRequested = undefined;
    handlers.approvalResolved = undefined;
  });

  it('preserves approval events received while a snapshot request is still pending', async () => {
    let resolveInitial!: (approvals: []) => void;
    const initialRequest = new Promise<[]>(resolve => { resolveInitial = resolve; });
    vi.mocked(getGlobalPendingApprovals)
      .mockReturnValueOnce(initialRequest)
      .mockResolvedValueOnce([]);

    const { result } = renderHook(() => useGlobalWorkflowApprovals());
    await waitFor(() => expect(getGlobalPendingApprovals).toHaveBeenCalledTimes(1));

    await act(async () => {
      await handlers.connectionReady?.();
    });

    const event: GlobalWorkflowApprovalEvent = {
      workspaceId: 'workspace-1',
      workspaceName: 'Workspace',
      approvalRequestId: 'approval-1',
      executionId: 'execution-1',
      ticketId: 'ticket-1',
      ticketTitle: 'Ticket',
      previousStepOutput: 'Output',
      previousStepName: 'Agent',
      createdAt: '2026-01-01T00:00:00Z',
    };
    act(() => handlers.approvalRequested?.(event));

    await act(async () => {
      resolveInitial([]);
      await initialRequest;
    });

    expect(result.current.approvals.map(approval => approval.approvalRequestId)).toEqual(['approval-1']);

    act(() => handlers.approvalResolved?.({ approvalRequestId: 'approval-1' }));
    expect(result.current.approvals).toEqual([]);
  });

  it('reloads persisted approvals when the connection becomes ready', async () => {
    const approval = {
      approvalRequestId: 'approval-1',
      workspaceId: 'workspace-1',
      workspaceName: 'Workspace',
      executionId: 'execution-1',
      ticketId: 'ticket-1',
      ticketTitle: 'Ticket',
      previousStepOutput: 'Output',
      createdAt: '2026-01-01T00:00:00Z',
    };
    vi.mocked(getGlobalPendingApprovals)
      .mockResolvedValueOnce([])
      .mockResolvedValueOnce([approval]);

    const { result } = renderHook(() => useGlobalWorkflowApprovals());
    await waitFor(() => expect(getGlobalPendingApprovals).toHaveBeenCalledTimes(1));

    await act(async () => {
      await handlers.connectionReady?.();
    });

    await waitFor(() => expect(result.current.approvals).toEqual([approval]));
    expect(getGlobalPendingApprovals).toHaveBeenCalledTimes(2);
  });
});
