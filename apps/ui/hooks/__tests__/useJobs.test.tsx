import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { JobSummary } from '../../types';
import { getJobs } from '../../services/jobService';
import { useJobs } from '../useJobs';

vi.mock('../../services/jobService', () => ({
  getJobs: vi.fn(),
}));

const makeJob = (id: string): JobSummary => ({
  id,
  workspaceId: 'workspace-1',
  agentId: 'agent-1',
  agentName: 'Agent Alpha',
  status: 'Running',
  triggerType: 'Ticket',
  createdAt: '2026-01-01T00:00:00Z',
});

describe('useJobs', () => {
  beforeEach(() => vi.clearAllMocks());

  it('does not let an older jobs request overwrite the latest refresh', async () => {
    type JobsResult = Awaited<ReturnType<typeof getJobs>>;
    let resolveOldRequest!: (result: JobsResult) => void;
    const oldRequest = new Promise<JobsResult>(resolve => { resolveOldRequest = resolve; });
    const latestResult = { items: [makeJob('latest-job')], total: 1, page: 1, pageSize: 20 };
    vi.mocked(getJobs)
      .mockReturnValueOnce(oldRequest)
      .mockResolvedValueOnce(latestResult);

    const { result } = renderHook(() => useJobs('workspace-1'));
    await waitFor(() => expect(getJobs).toHaveBeenCalledTimes(1));

    await act(async () => { await result.current.refetch(); });
    expect(result.current.items.map(job => job.id)).toEqual(['latest-job']);

    await act(async () => {
      resolveOldRequest({ items: [makeJob('old-job')], total: 1, page: 1, pageSize: 20 });
      await oldRequest;
    });

    expect(result.current.items.map(job => job.id)).toEqual(['latest-job']);
  });
});
