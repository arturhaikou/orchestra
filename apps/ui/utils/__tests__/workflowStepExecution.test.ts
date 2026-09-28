import { WorkflowStepExecution } from '../../types';
import { getLatestStepExecution, updateLatestStepExecutionStatus } from '../workflowStepExecution';

const makeStepExecution = (id: string, stepIndex: number, status: WorkflowStepExecution['status']): WorkflowStepExecution => ({
  id,
  workflowExecutionId: 'execution-1',
  stepIndex,
  status,
  startedAt: '2026-01-01T12:00:00Z',
});

describe('getLatestStepExecution', () => {
  it('returns the most recent execution of a step for loopbacks and retries', () => {
    const earlier = makeStepExecution('first', 2, 'Completed');
    const latest = makeStepExecution('second', 2, 'WaitingForInput');

    expect(getLatestStepExecution([
      earlier,
      makeStepExecution('other', 3, 'Running'),
      latest,
    ], 2)).toBe(latest);
  });

  it('returns undefined when the step has never executed', () => {
    expect(getLatestStepExecution([], 1)).toBeUndefined();
  });

  it('updates the latest execution status without changing earlier loopback records', () => {
    const earlier = makeStepExecution('first', 2, 'Completed');
    const latest = makeStepExecution('second', 2, 'Running');
    const otherStep = makeStepExecution('other', 3, 'Running');

    expect(updateLatestStepExecutionStatus([earlier, latest, otherStep], 2, 'WaitingForInput')).toEqual([
      earlier,
      { ...latest, status: 'WaitingForInput' },
      otherStep,
    ]);
  });
});
