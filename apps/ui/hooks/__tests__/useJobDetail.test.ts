import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { JobDetail, JobStatus, JobStep } from '../../types';
import { getJobDetail } from '../../services/jobService';
import { useJobDetail } from '../useJobDetail';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void) | undefined,
  stepAdded: undefined as ((event: {
    jobId: string;
    stepId: string;
    stepType: string;
    sequence: number;
    timestamp: string;
    content: string;
    isJson: boolean;
    isError: boolean;
  }) => void) | undefined,
  statusChanged: undefined as ((event: { jobId: string; newStatus: string }) => void) | undefined,
}));

vi.mock('../../services/jobService', () => ({
  getJobDetail: vi.fn(),
}));

vi.mock('../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onJobStepAdded: vi.fn((handler: typeof handlers.stepAdded) => {
    handlers.stepAdded = handler;
    return vi.fn();
  }),
  onJobStatusChanged: vi.fn((handler: typeof handlers.statusChanged) => {
    handlers.statusChanged = handler;
    return vi.fn();
  }),
}));

const makeJob = (steps: JobStep[] = [], status: JobStatus = 'Running'): JobDetail => ({
  id: 'job-1',
  workspaceId: 'workspace-1',
  agentId: 'agent-1',
  agentName: 'Agent Alpha',
  status,
  triggerType: 'Ticket',
  createdAt: '2026-01-01T00:00:00Z',
  initialPrompt: 'Do the work',
  steps,
});

const liveStep: JobStep = {
  id: 'step-1',
  stepType: 'ThinkingMessage',
  sequence: 1,
  timestamp: '2026-01-01T00:00:01Z',
  content: 'Working',
  isJson: false,
  isError: false,
};

const emitLiveStep = () => handlers.stepAdded?.({
  jobId: 'job-1',
  stepId: liveStep.id,
  stepType: liveStep.stepType,
  sequence: liveStep.sequence,
  timestamp: liveStep.timestamp,
  content: liveStep.content ?? '',
  isJson: liveStep.isJson,
  isError: liveStep.isError,
});

describe('useJobDetail', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
    handlers.stepAdded = undefined;
    handlers.statusChanged = undefined;
  });

  it('finishes the initial load and retains events received while the request is pending', async () => {
    let resolveInitial!: (job: JobDetail) => void;
    const initialRequest = new Promise<JobDetail>(resolve => { resolveInitial = resolve; });
    vi.mocked(getJobDetail)
      .mockReturnValueOnce(initialRequest)
      .mockResolvedValueOnce(makeJob([liveStep], 'Completed'));

    const { result } = renderHook(() => useJobDetail('job-1'));
    await waitFor(() => expect(getJobDetail).toHaveBeenCalledTimes(1));

    act(() => { void handlers.connectionReady?.(); });
    expect(getJobDetail).toHaveBeenCalledTimes(1);
    act(() => handlers.stepAdded?.({
      jobId: 'job-1',
      stepId: liveStep.id,
      stepType: liveStep.stepType,
      sequence: liveStep.sequence,
      timestamp: liveStep.timestamp,
      content: liveStep.content!,
      isJson: liveStep.isJson,
      isError: liveStep.isError,
    }));
    expect(getJobDetail).toHaveBeenCalledTimes(1);
    act(() => handlers.statusChanged?.({ jobId: 'job-1', newStatus: 'Completed' }));
    expect(getJobDetail).toHaveBeenCalledTimes(1);

    await act(async () => {
      resolveInitial(makeJob());
      await initialRequest;
    });

    await waitFor(() => expect(getJobDetail).toHaveBeenCalledTimes(2));
    await waitFor(() => expect(result.current.isLoading).toBe(false));
    expect(result.current.job?.steps.map(step => step.id)).toEqual(['step-1']);
    expect(result.current.job?.status).toBe('Completed');
  });

  it('does not let an older refresh overwrite a live step event', async () => {
    let resolveRefresh!: (job: JobDetail) => void;
    const staleRefresh = new Promise<JobDetail>(resolve => { resolveRefresh = resolve; });
    vi.mocked(getJobDetail)
      .mockResolvedValueOnce(makeJob())
      .mockReturnValueOnce(staleRefresh);

    const { result } = renderHook(() => useJobDetail('job-1'));
    await waitFor(() => expect(result.current.isLoading).toBe(false));

    let refreshPromise!: Promise<void>;
    act(() => { refreshPromise = result.current.refetch(); });
    await waitFor(() => expect(getJobDetail).toHaveBeenCalledTimes(2));
    act(() => {
      emitLiveStep();
      emitLiveStep();
    });

    await act(async () => {
      resolveRefresh(makeJob());
      await Promise.all([staleRefresh, refreshPromise]);
    });

    expect(result.current.job?.steps.map(step => step.id)).toEqual(['step-1']);
  });

  it('does not append a duplicate live step event twice', async () => {
    vi.mocked(getJobDetail).mockResolvedValue(makeJob());
    const { result } = renderHook(() => useJobDetail('job-1'));
    await waitFor(() => expect(result.current.isLoading).toBe(false));

    act(() => {
      emitLiveStep();
      emitLiveStep();
    });

    await waitFor(() => expect(result.current.job?.steps.map(step => step.id)).toEqual(['step-1']));
    expect(getJobDetail).toHaveBeenCalledTimes(1);
  });
});
