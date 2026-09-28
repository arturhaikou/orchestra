import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import WorkflowExecutionPage from '../WorkflowExecutionPage';
import { getWorkflowDefinition, getWorkflowExecution } from '../../../services/workflowService';
import { WorkflowStep } from '../../../types';

interface StepStartedEvent {
  workflowExecutionId: string;
  ticketId: string;
  stepIndex: number;
}

interface StepCompletedEvent extends StepStartedEvent {
  status: string;
}

interface StepJobAssignedEvent extends StepStartedEvent {
  jobId: string;
}

interface StatusChangedEvent extends StepStartedEvent {
  status: string;
}

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void) | undefined,
  stepStarted: undefined as ((event: StepStartedEvent) => void) | undefined,
  stepCompleted: undefined as ((event: StepCompletedEvent) => void) | undefined,
  jobAssigned: undefined as ((event: StepJobAssignedEvent) => void) | undefined,
  statusChanged: undefined as ((event: StatusChangedEvent) => void) | undefined,
}));

vi.mock('react-router-dom', () => ({
  useParams: () => ({ workspaceId: 'workspace-1', executionId: 'execution-1' }),
  useNavigate: () => vi.fn(),
}));

vi.mock('../../../hooks/useSignalRReady', () => ({
  useSignalRReady: () => true,
}));

vi.mock('../../../services/workflowService', () => ({
  getWorkflowExecution: vi.fn(),
  getWorkflowDefinition: vi.fn(),
}));

vi.mock('../../../services/jobService', () => ({
  cancelJob: vi.fn(),
}));

vi.mock('../../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onWorkflowStepStarted: vi.fn((handler: (event: StepStartedEvent) => void) => {
    handlers.stepStarted = handler;
    return vi.fn();
  }),
  onWorkflowStepCompleted: vi.fn((handler: (event: StepCompletedEvent) => void) => {
    handlers.stepCompleted = handler;
    return vi.fn();
  }),
  onWorkflowExecutionStatusChanged: vi.fn((handler: (event: StatusChangedEvent) => void) => {
    handlers.statusChanged = handler;
    return vi.fn();
  }),
  onWorkflowStepJobAssigned: vi.fn((handler: (event: StepJobAssignedEvent) => void) => {
    handlers.jobAssigned = handler;
    return vi.fn();
  }),
  onReconnected: vi.fn(() => vi.fn()),
}));

vi.mock('../../workflows/execution/WorkflowExecutionCanvas', () => ({
  default: ({
    onNodeClick,
  }: {
    onNodeClick?: (stepId: string, step: WorkflowStep) => void;
  }) => (
    <button
      type="button"
      onClick={() => onNodeClick?.('agent-step', {
        id: 'agent-step',
        workflowDefinitionId: 'definition-1',
        order: 0,
        agentId: 'agent-1',
        agentName: 'Agent Alpha',
        passPreviousOutput: false,
        systemTools: [],
      })}
    >
      Workflow canvas
    </button>
  ),
}));

vi.mock('../../workflows/execution/JobDetailPanel', () => ({
  default: ({
    step,
    jobId,
  }: {
    step: WorkflowStep;
    jobId?: string;
  }) => (
    <div>
      <div>Selected step: {step.id}</div>
      <div>Job detail: {jobId ?? 'none'}</div>
    </div>
  ),
}));

describe('WorkflowExecutionPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
    handlers.stepStarted = undefined;
    handlers.stepCompleted = undefined;
    handlers.jobAssigned = undefined;
    handlers.statusChanged = undefined;
    vi.mocked(getWorkflowExecution).mockResolvedValue({
      id: 'execution-1',
      workflowDefinitionId: 'definition-1',
      ticketId: 'ticket-1',
      workspaceId: 'workspace-1',
      status: 'WaitingForInput',
      currentStepIndex: 0,
      stepExecutions: [],
      workflowJobId: 'job-1',
      startedAt: '2026-01-01T00:00:00Z',
    });
    vi.mocked(getWorkflowDefinition).mockResolvedValue({
      id: 'definition-1',
      workspaceId: 'workspace-1',
      name: 'Test workflow',
      steps: [
        {
          id: 'agent-step',
          workflowDefinitionId: 'definition-1',
          order: 0,
          agentId: 'agent-1',
          agentName: 'Agent Alpha',
          passPreviousOutput: false,
          systemTools: [],
        },
      ],
      createdAt: '2026-01-01T00:00:00Z',
    });
  });

  it('reloads persisted execution state when the SignalR connection becomes ready', async () => {
    render(<WorkflowExecutionPage />);

    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(handlers.connectionReady).toBeDefined());

    vi.mocked(getWorkflowExecution).mockResolvedValue({
      id: 'execution-1',
      workflowDefinitionId: 'definition-1',
      ticketId: 'ticket-1',
      workspaceId: 'workspace-1',
      status: 'Running',
      currentStepIndex: 0,
      stepExecutions: [],
      workflowJobId: 'job-1',
      startedAt: '2026-01-01T00:00:00Z',
    });

    await act(async () => {
      handlers.connectionReady?.();
      await Promise.resolve();
    });

    await waitFor(() => expect(screen.getByText('Running')).toBeInTheDocument());
    expect(getWorkflowDefinition).toHaveBeenCalledTimes(1);
  });

  it('refreshes execution state when the browser tab becomes visible', async () => {
    render(<WorkflowExecutionPage />);

    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    const originalVisibilityDescriptor = Object.getOwnPropertyDescriptor(document, 'visibilityState');
    try {
      Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'hidden' });
      document.dispatchEvent(new Event('visibilitychange'));

      vi.mocked(getWorkflowExecution).mockResolvedValue({
        id: 'execution-1',
        workflowDefinitionId: 'definition-1',
        ticketId: 'ticket-1',
        workspaceId: 'workspace-1',
        status: 'Running',
        currentStepIndex: 0,
        stepExecutions: [],
        workflowJobId: 'job-1',
        startedAt: '2026-01-01T00:00:00Z',
      });
      Object.defineProperty(document, 'visibilityState', { configurable: true, value: 'visible' });

      await act(async () => {
        document.dispatchEvent(new Event('visibilitychange'));
        await Promise.resolve();
      });

      await waitFor(() => expect(screen.getByText('Running')).toBeInTheDocument());
    } finally {
      if (originalVisibilityDescriptor) {
        Object.defineProperty(document, 'visibilityState', originalVisibilityDescriptor);
      } else {
        Reflect.deleteProperty(document, 'visibilityState');
      }
    }
  });

  it('clears the waiting status when a workflow step starts', async () => {
    render(<WorkflowExecutionPage />);

    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(handlers.stepStarted).toBeDefined());

    act(() => handlers.stepStarted?.({
      workflowExecutionId: 'execution-1',
      ticketId: 'ticket-1',
      stepIndex: 1,
    }));

    expect(screen.getByText('Running')).toBeInTheDocument();
    expect(screen.queryByText('Waiting Input')).not.toBeInTheDocument();
  });

  it('clears the current step waiting status when execution resumes', async () => {
    render(<WorkflowExecutionPage />);

    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(handlers.statusChanged).toBeDefined());

    await act(async () => {
      handlers.statusChanged?.({
        workflowExecutionId: 'execution-1',
        ticketId: 'ticket-1',
        stepIndex: 0,
        status: 'Running',
      });
      await Promise.resolve();
    });

    expect(screen.getByText('Running')).toBeInTheDocument();
    expect(screen.queryByText('Waiting Input')).not.toBeInTheDocument();
  });

  it('does not let an older completion refresh overwrite a newer step-start event', async () => {
    let resolveStaleRefresh!: (execution: Awaited<ReturnType<typeof getWorkflowExecution>>) => void;
    const staleRefresh = new Promise<Awaited<ReturnType<typeof getWorkflowExecution>>>(resolve => {
      resolveStaleRefresh = resolve;
    });

    render(<WorkflowExecutionPage />);
    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(getWorkflowExecution).toHaveBeenCalledTimes(1));

    vi.mocked(getWorkflowExecution).mockReturnValueOnce(staleRefresh);
    await act(async () => {
      handlers.stepCompleted?.({
        workflowExecutionId: 'execution-1',
        ticketId: 'ticket-1',
        stepIndex: 0,
        status: 'WaitingForInput',
      });
      await Promise.resolve();
    });
    act(() => handlers.stepStarted?.({
      workflowExecutionId: 'execution-1',
      ticketId: 'ticket-1',
      stepIndex: 1,
    }));

    await act(async () => {
      resolveStaleRefresh({
        id: 'execution-1',
        workflowDefinitionId: 'definition-1',
        ticketId: 'ticket-1',
        workspaceId: 'workspace-1',
        status: 'WaitingForInput',
        currentStepIndex: 0,
        stepExecutions: [],
        workflowJobId: 'job-1',
        startedAt: '2026-01-01T00:00:00Z',
      });
      await staleRefresh;
    });

    expect(screen.getByText('Running')).toBeInTheDocument();
    expect(screen.queryByText('Waiting Input')).not.toBeInTheDocument();
  });

  it('associates a restarted step with its existing job after the assignment event', async () => {
    vi.mocked(getWorkflowExecution).mockResolvedValueOnce({
      id: 'execution-1',
      workflowDefinitionId: 'definition-1',
      ticketId: 'ticket-1',
      workspaceId: 'workspace-1',
      status: 'WaitingForInput',
      currentStepIndex: 0,
      stepExecutions: [{
        id: 'previous-attempt',
        workflowExecutionId: 'execution-1',
        stepIndex: 0,
        status: 'Completed',
        jobId: 'previous-job',
        startedAt: '2026-01-01T00:00:00Z',
        completedAt: '2026-01-01T00:01:00Z',
      }],
      workflowJobId: 'job-1',
      startedAt: '2026-01-01T00:00:00Z',
    });

    render(<WorkflowExecutionPage />);
    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(handlers.stepStarted).toBeDefined());

    fireEvent.click(screen.getByRole('button', { name: 'Workflow canvas' }));
    expect(screen.getByText('Job detail: previous-job')).toBeInTheDocument();

    act(() => handlers.stepStarted?.({
      workflowExecutionId: 'execution-1',
      ticketId: 'ticket-1',
      stepIndex: 0,
    }));
    expect(screen.getByText('Job detail: previous-job')).toBeInTheDocument();

    act(() => handlers.jobAssigned?.({
      workflowExecutionId: 'execution-1',
      ticketId: 'ticket-1',
      stepIndex: 0,
      jobId: 'agent-job',
    }));

    expect(screen.getByText('Job detail: agent-job')).toBeInTheDocument();
  });

  it('keeps the selected step and details panel open when the step completes', async () => {
    render(<WorkflowExecutionPage />);
    await waitFor(() => expect(screen.getByText('Waiting Input')).toBeInTheDocument());
    await waitFor(() => expect(handlers.stepCompleted).toBeDefined());

    const canvas = screen.getByRole('button', { name: 'Workflow canvas' });
    fireEvent.click(canvas);

    expect(screen.getByText('Selected step: agent-step')).toBeInTheDocument();
    expect(screen.getByText('Job detail: none')).toBeInTheDocument();

    await act(async () => {
      handlers.stepCompleted?.({
        workflowExecutionId: 'execution-1',
        ticketId: 'ticket-1',
        stepIndex: 0,
        status: 'Completed',
      });
      await Promise.resolve();
    });

    expect(screen.getByText('Selected step: agent-step')).toBeInTheDocument();
    expect(screen.getByText('Job detail: none')).toBeInTheDocument();
  });
});
