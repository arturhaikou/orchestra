import { act, fireEvent, render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { JobSummary, WorkflowDefinition, WorkflowExecution } from '../../../types';
import { getWorkflowDefinition, getWorkflowExecution } from '../../../services/workflowService';
import WorkflowJobCard from '../WorkflowJobCard';

const handlers = vi.hoisted(() => ({
  navigate: vi.fn(),
  stepStarted: undefined as ((event: { workflowExecutionId: string }) => void) | undefined,
}));

vi.mock('react-router-dom', () => ({
  useNavigate: () => handlers.navigate,
}));

vi.mock('../../../hooks/useSignalRReady', () => ({
  useSignalRReady: () => true,
}));

vi.mock('../../../services/jobService', () => ({
  cancelJob: vi.fn(),
}));

vi.mock('../../../services/workflowService', () => ({
  getWorkflowDefinition: vi.fn(),
  getWorkflowExecution: vi.fn(),
}));

vi.mock('../../../services/signalRService', () => ({
  onConnectionReady: vi.fn(() => vi.fn()),
  onReconnected: vi.fn(() => vi.fn()),
  onWorkflowExecutionStatusChanged: vi.fn(() => vi.fn()),
  onWorkflowStepCompleted: vi.fn(() => vi.fn()),
  onWorkflowStepJobAssigned: vi.fn(() => vi.fn()),
  onWorkflowStepStarted: vi.fn((handler: (event: { workflowExecutionId: string }) => void) => {
    handlers.stepStarted = handler;
    return vi.fn();
  }),
}));

const workflowJob: JobSummary = {
  id: 'workflow-job',
  workspaceId: 'workspace-1',
  agentId: 'workflow-agent',
  agentName: 'Test workflow',
  status: 'Running',
  triggerType: 'Ticket',
  createdAt: '2026-01-01T00:00:00Z',
  workflowExecutionId: 'execution-1',
};

const workflowDefinition: WorkflowDefinition = {
  id: 'definition-1',
  workspaceId: 'workspace-1',
  name: 'Test workflow',
  createdAt: '2026-01-01T00:00:00Z',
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
    {
      id: 'approval-step',
      workflowDefinitionId: 'definition-1',
      order: 1,
      agentName: '',
      passPreviousOutput: false,
      systemTools: [],
      stepType: 'HumanApproval',
    },
  ],
};

const workflowExecution: WorkflowExecution = {
  id: 'execution-1',
  workflowDefinitionId: 'definition-1',
  ticketId: 'ticket-1',
  workspaceId: 'workspace-1',
  status: 'WaitingForInput',
  currentStepIndex: 1,
  startedAt: '2026-01-01T00:00:00Z',
  stepExecutions: [
    {
      id: 'agent-first-run',
      workflowExecutionId: 'execution-1',
      stepIndex: 0,
      jobId: 'agent-job',
      status: 'Completed',
      startedAt: '2026-01-01T00:00:00Z',
    },
    {
      id: 'agent-loopback-run',
      workflowExecutionId: 'execution-1',
      stepIndex: 0,
      jobId: 'agent-job',
      status: 'Running',
      startedAt: '2026-01-01T00:01:00Z',
    },
    {
      id: 'approval-run',
      workflowExecutionId: 'execution-1',
      stepIndex: 1,
      status: 'WaitingForInput',
      startedAt: '2026-01-01T00:02:00Z',
    },
  ],
};

describe('WorkflowJobCard workflow nodes', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.stepStarted = undefined;
    vi.mocked(getWorkflowExecution).mockResolvedValue(workflowExecution);
    vi.mocked(getWorkflowDefinition).mockResolvedValue(workflowDefinition);
  });

  it('shows the latest loopback status and human approval status as workflow nodes', async () => {
    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[]}
        workspaceId="workspace-1"
      />,
    );

    expect(await screen.findByRole('button', { name: 'Agent Alpha: Running' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Human approval: Waiting Input' })).toBeInTheDocument();
    expect(screen.getAllByRole('button', { name: /Agent Alpha|Human approval/ })).toHaveLength(2);

    fireEvent.click(screen.getByRole('button', { name: 'Human approval: Waiting Input' }));
    expect(handlers.navigate).toHaveBeenCalledWith('/workspaces/workspace-1/workflow-executions/execution-1');
  });

  it('keeps agent node navigation linked to its latest child job', async () => {
    const stepJob: JobSummary = {
      ...workflowJob,
      id: 'agent-job',
      agentId: 'agent-1',
      agentName: 'Agent Alpha',
      workflowExecutionId: null,
    };

    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[stepJob]}
        workspaceId="workspace-1"
      />,
    );

    fireEvent.click(await screen.findByRole('button', { name: 'Agent Alpha: Running' }));
    expect(handlers.navigate).toHaveBeenCalledWith('/workspaces/workspace-1/jobs/agent-job');
  });

  it('prefers an active workflow attempt over a stale completed child job', async () => {
    const staleCompletedJob: JobSummary = {
      ...workflowJob,
      id: 'agent-job',
      agentId: 'agent-1',
      agentName: 'Agent Alpha',
      status: 'Completed',
      workflowExecutionId: null,
    };

    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[staleCompletedJob]}
        workspaceId="workspace-1"
      />,
    );

    expect(await screen.findByRole('button', { name: 'Agent Alpha: Running' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Agent Alpha: Completed' })).not.toBeInTheDocument();
  });

  it('hides workflow nodes that have not started yet', async () => {
    const pendingDefinition: WorkflowDefinition = {
      ...workflowDefinition,
      steps: [
        ...workflowDefinition.steps,
        {
          id: 'pending-step',
          workflowDefinitionId: 'definition-1',
          order: 2,
          agentId: 'agent-2',
          agentName: 'Agent Beta',
          passPreviousOutput: false,
          systemTools: [],
        },
      ],
    };
    const runningExecution: WorkflowExecution = {
      ...workflowExecution,
      status: 'Running',
      stepExecutions: [workflowExecution.stepExecutions[2]],
    };
    vi.mocked(getWorkflowExecution).mockResolvedValue(runningExecution);
    vi.mocked(getWorkflowDefinition).mockResolvedValue(pendingDefinition);

    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[]}
        workspaceId="workspace-1"
      />,
    );

    expect(await screen.findByRole('button', { name: 'Human approval: Waiting Input' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Agent Alpha: Pending' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Agent Beta: Pending' })).not.toBeInTheDocument();
  });

  it('does not render child-job rows while workflow data is loading', async () => {
    let resolveExecution!: (execution: WorkflowExecution) => void;
    const executionRequest = new Promise<WorkflowExecution>(resolve => {
      resolveExecution = resolve;
    });
    const stepJob: JobSummary = {
      ...workflowJob,
      id: 'agent-job',
      agentId: 'agent-1',
      agentName: 'Agent Alpha',
      workflowExecutionId: null,
    };
    vi.mocked(getWorkflowExecution).mockReturnValue(executionRequest);

    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[stepJob]}
        workspaceId="workspace-1"
      />,
    );

    expect(screen.getByText('Loading workflow steps...')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Agent Alpha/ })).not.toBeInTheDocument();

    await act(async () => {
      resolveExecution(workflowExecution);
      await executionRequest;
    });
  });

  it('shows cancelled for unfinished and never-started nodes while preserving completed nodes', async () => {
    const cancelledDefinition: WorkflowDefinition = {
      ...workflowDefinition,
      steps: [
        ...workflowDefinition.steps,
        {
          id: 'unstarted-step',
          workflowDefinitionId: 'definition-1',
          order: 2,
          agentId: 'agent-2',
          agentName: 'Agent Beta',
          passPreviousOutput: false,
          systemTools: [],
        },
      ],
    };
    const cancelledExecution: WorkflowExecution = {
      ...workflowExecution,
      status: 'Cancelled',
      stepExecutions: [workflowExecution.stepExecutions[0], workflowExecution.stepExecutions[2]],
    };
    vi.mocked(getWorkflowExecution).mockResolvedValue(cancelledExecution);
    vi.mocked(getWorkflowDefinition).mockResolvedValue(cancelledDefinition);

    render(
      <WorkflowJobCard
        job={{ ...workflowJob, status: 'Cancelled' }}
        stepJobs={[]}
        workspaceId="workspace-1"
      />,
    );

    expect(await screen.findByRole('button', { name: 'Agent Alpha: Completed' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Human approval: Cancelled' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Agent Beta: Cancelled' })).toBeInTheDocument();
  });

  it('keeps the newest workflow refresh when older SignalR refreshes finish later', async () => {
    const completedExecution: WorkflowExecution = {
      ...workflowExecution,
      stepExecutions: workflowExecution.stepExecutions.map(stepExecution =>
        stepExecution.id === 'agent-loopback-run'
          ? { ...stepExecution, status: 'Completed' }
          : stepExecution
      ),
    };
    const runningExecution: WorkflowExecution = {
      ...workflowExecution,
      stepExecutions: workflowExecution.stepExecutions.map(stepExecution =>
        stepExecution.id === 'agent-loopback-run'
          ? { ...stepExecution, status: 'Running' }
          : stepExecution
      ),
    };
    vi.mocked(getWorkflowExecution).mockResolvedValueOnce(completedExecution);

    render(
      <WorkflowJobCard
        job={workflowJob}
        stepJobs={[]}
        workspaceId="workspace-1"
      />,
    );

    expect(await screen.findByRole('button', { name: 'Agent Alpha: Completed' })).toBeInTheDocument();

    let resolveOldRefresh!: (execution: WorkflowExecution) => void;
    let resolveNewRefresh!: (execution: WorkflowExecution) => void;
    const oldRefresh = new Promise<WorkflowExecution>(resolve => { resolveOldRefresh = resolve; });
    const newRefresh = new Promise<WorkflowExecution>(resolve => { resolveNewRefresh = resolve; });
    vi.mocked(getWorkflowExecution)
      .mockReturnValueOnce(oldRefresh)
      .mockReturnValueOnce(newRefresh);

    act(() => handlers.stepStarted?.({ workflowExecutionId: 'execution-1' }));
    act(() => handlers.stepStarted?.({ workflowExecutionId: 'execution-1' }));

    await waitFor(() => expect(getWorkflowExecution).toHaveBeenCalledTimes(3));
    await act(async () => {
      resolveNewRefresh(runningExecution);
      await newRefresh;
    });
    await act(async () => {
      resolveOldRefresh(completedExecution);
      await oldRefresh;
    });

    expect(screen.getByRole('button', { name: 'Agent Alpha: Running' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Agent Alpha: Completed' })).not.toBeInTheDocument();
  });
});
