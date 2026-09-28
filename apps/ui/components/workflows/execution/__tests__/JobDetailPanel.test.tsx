import { act, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getJobDetail } from '../../../../services/jobService';
import { JobDetail, JobStep, JobStepType, WorkflowStep } from '../../../../types';
import JobDetailPanel from '../JobDetailPanel';

interface JobStepAddedTestEvent {
  jobId: string;
  stepId: string;
  stepType: JobStepType | number;
  sequence: number;
  timestamp: string;
  isJson: boolean;
  isError: boolean;
}

const handlers = vi.hoisted(() => ({
  jobStepAdded: undefined as ((event: JobStepAddedTestEvent) => void) | undefined,
}));

vi.mock('../../../../services/jobService', () => ({
  getJobDetail: vi.fn(),
}));

vi.mock('../../../../services/signalRService', () => ({
  onConnectionReady: vi.fn(() => vi.fn()),
  onJobStepAdded: vi.fn((handler: (event: JobStepAddedTestEvent) => void) => {
    handlers.jobStepAdded = handler;
    return vi.fn();
  }),
  onJobStatusChanged: vi.fn(() => vi.fn()),
}));

vi.mock('../../../../hooks/useSignalRReady', () => ({
  useSignalRReady: () => true,
}));

const approvalStep: WorkflowStep = {
  id: 'approval',
  workflowDefinitionId: 'workflow-1',
  order: 1,
  agentName: '',
  passPreviousOutput: false,
  systemTools: [],
  stepType: 'HumanApproval',
};

const agentStep: WorkflowStep = {
  id: 'agent-step',
  workflowDefinitionId: 'workflow-1',
  order: 0,
  agentName: 'Agent Alpha',
  passPreviousOutput: false,
  systemTools: [],
};

const jobDetail: JobDetail = {
  id: 'job-1',
  workspaceId: 'workspace-1',
  agentId: 'agent-1',
  agentName: 'Agent Alpha',
  status: 'Running',
  triggerType: 'ManualApi',
  createdAt: '2026-01-01T00:00:00Z',
  initialPrompt: '',
  steps: [],
};

describe('JobDetailPanel approval state', () => {
  const onClose = vi.fn();

  beforeEach(() => {
    vi.clearAllMocks();
    handlers.jobStepAdded = undefined;
    vi.mocked(getJobDetail).mockResolvedValue(jobDetail);
  });

  it('shows the waiting state instead of an agent not-started placeholder', () => {
    render(
      <JobDetailPanel
        step={approvalStep}
        stepExecutionStatus="WaitingForInput"
        onClose={onClose}
      />,
    );

    expect(screen.getByText('Human approval')).toBeInTheDocument();
    expect(screen.getByText('Awaiting user approval.')).toBeInTheDocument();
    expect(screen.getByText('Waiting Input')).toBeInTheDocument();
    expect(screen.queryByText('Not started yet.')).not.toBeInTheDocument();
  });

  it.each([
    ['Pending', 'Approval has not been requested yet.'],
    ['Completed', 'Approval step completed.'],
    ['Failed', 'Approval step failed.'],
    ['Cancelled', 'Approval step cancelled.'],
  ] as const)('shows the appropriate %s approval state', (status, message) => {
    render(
      <JobDetailPanel
        step={approvalStep}
        stepExecutionStatus={status}
        onClose={onClose}
      />,
    );

    expect(screen.getByText(message)).toBeInTheDocument();
  });

  it('reconciles a duplicate completion hint received during initial loading', async () => {
    let resolveInitial!: (job: JobDetail) => void;
    const initialRequest = new Promise<JobDetail>(resolve => { resolveInitial = resolve; });
    const persistedStep: JobStep = {
      id: 'step-1',
      stepType: 'AgentCompleted',
      sequence: 1,
      timestamp: '2026-01-01T00:00:01Z',
      isJson: false,
      isError: false,
    };
    vi.mocked(getJobDetail)
      .mockReturnValueOnce(initialRequest)
      .mockResolvedValueOnce({ ...jobDetail, steps: [persistedStep] });

    render(
      <JobDetailPanel
        step={agentStep}
        jobId="job-1"
        onClose={onClose}
      />,
    );
    await waitFor(() => expect(handlers.jobStepAdded).toBeDefined());

    act(() => {
      const event = {
        jobId: 'job-1',
        stepId: persistedStep.id,
        stepType: persistedStep.stepType,
        sequence: persistedStep.sequence,
        timestamp: persistedStep.timestamp,
        isJson: persistedStep.isJson,
        isError: persistedStep.isError,
      };
      handlers.jobStepAdded?.(event);
      handlers.jobStepAdded?.(event);
    });

    await act(async () => {
      resolveInitial(jobDetail);
      await initialRequest;
    });

    expect(await screen.findByText('Agent completed')).toBeInTheDocument();
    expect(getJobDetail).toHaveBeenCalledTimes(2);
  });

  it('adds AgentCompleted events from the selected job to the timeline once', async () => {
    render(
      <JobDetailPanel
        step={agentStep}
        jobId="job-1"
        onClose={onClose}
      />,
    );

    await screen.findByText('No steps recorded yet.');
    await waitFor(() => expect(handlers.jobStepAdded).toBeDefined());
    const handler = handlers.jobStepAdded;
    if (!handler) throw new Error('Job timeline event handler was not registered');

    act(() => handler({
      jobId: 'other-job',
      stepId: 'other-completed',
      stepType: 4,
      sequence: 1,
      timestamp: '2026-01-01T00:00:00Z',
      isJson: false,
      isError: false,
    }));
    act(() => handler({
      jobId: 'job-1',
      stepId: 'thinking',
      stepType: 'ThinkingMessage',
      sequence: 1,
      timestamp: '2026-01-01T00:00:01Z',
      isJson: false,
      isError: false,
    }));

    await act(async () => {
      const completedEvent = {
        jobId: 'job-1',
        stepId: 'agent-completed',
        stepType: 4,
        sequence: 2,
        timestamp: '2026-01-01T00:00:02Z',
        isJson: false,
        isError: false,
      };
      handler(completedEvent);
      handler(completedEvent);
    });

    expect(screen.getAllByText('Agent completed')).toHaveLength(1);
  });
});
