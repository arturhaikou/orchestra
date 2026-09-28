import { render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { WorkflowDefinition, WorkflowExecution } from '../../../types';
import { getWorkflowDefinition, getWorkflowExecutionsByTicket } from '../../../services/workflowService';
import WorkflowExecutionView from '../WorkflowExecutionView';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void) | undefined,
}));

vi.mock('../../../services/workflowService', () => ({
  getWorkflowDefinition: vi.fn(),
  getWorkflowExecutionsByTicket: vi.fn(),
}));

vi.mock('../../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onWorkflowStepStarted: vi.fn(() => vi.fn()),
  onWorkflowStepCompleted: vi.fn(() => vi.fn()),
  onWorkflowExecutionStatusChanged: vi.fn(() => vi.fn()),
}));

const definition: WorkflowDefinition = {
  id: 'definition-1',
  workspaceId: 'workspace-1',
  name: 'Test workflow',
  createdAt: '2026-01-01T00:00:00Z',
  steps: [
    {
      id: 'completed-step',
      workflowDefinitionId: 'definition-1',
      order: 0,
      agentId: 'agent-1',
      agentName: 'Completed agent',
      passPreviousOutput: false,
      systemTools: [],
    },
    {
      id: 'waiting-step',
      workflowDefinitionId: 'definition-1',
      order: 1,
      agentId: 'agent-2',
      agentName: 'Waiting agent',
      passPreviousOutput: false,
      systemTools: [],
    },
    {
      id: 'unstarted-step',
      workflowDefinitionId: 'definition-1',
      order: 2,
      agentId: 'agent-3',
      agentName: 'Unstarted agent',
      passPreviousOutput: false,
      systemTools: [],
    },
  ],
};

const execution: WorkflowExecution = {
  id: 'execution-1',
  workflowDefinitionId: 'definition-1',
  ticketId: 'ticket-1',
  workspaceId: 'workspace-1',
  status: 'Cancelled',
  currentStepIndex: 1,
  startedAt: '2026-01-01T00:00:00Z',
  stepExecutions: [
    {
      id: 'completed-attempt',
      workflowExecutionId: 'execution-1',
      stepIndex: 0,
      status: 'Completed',
      startedAt: '2026-01-01T00:00:00Z',
    },
    {
      id: 'waiting-attempt',
      workflowExecutionId: 'execution-1',
      stepIndex: 1,
      status: 'WaitingForInput',
      startedAt: '2026-01-01T00:01:00Z',
    },
  ],
};

describe('WorkflowExecutionView', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
    vi.mocked(getWorkflowDefinition).mockResolvedValue(definition);
    vi.mocked(getWorkflowExecutionsByTicket).mockResolvedValue([execution]);
  });

  it('preserves completed steps and marks unfinished and unstarted steps cancelled', async () => {
    render(<WorkflowExecutionView ticketId="ticket-1" workflowDefinitionId="definition-1" />);

    const completedNode = (await screen.findByText('Completed agent')).parentElement?.parentElement;
    const waitingNode = screen.getByText('Waiting agent').parentElement?.parentElement;
    const unstartedNode = screen.getByText('Unstarted agent').parentElement?.parentElement;

    expect(completedNode).toHaveClass('text-green-400');
    expect(waitingNode).toHaveClass('text-textMuted');
    expect(unstartedNode).toHaveClass('text-textMuted');
    expect(completedNode?.querySelector('svg.lucide-circle-check')).not.toBeNull();
    expect(waitingNode?.querySelector('svg.lucide-circle-x')).not.toBeNull();
    expect(unstartedNode?.querySelector('svg.lucide-circle-x')).not.toBeNull();
    expect(screen.getByText('Cancelled')).toBeInTheDocument();
  });

  it('reloads persisted execution state when the SignalR connection becomes ready', async () => {
    render(<WorkflowExecutionView ticketId="ticket-1" workflowDefinitionId="definition-1" />);
    await screen.findByText('Cancelled');

    vi.mocked(getWorkflowExecutionsByTicket).mockResolvedValue([{
      ...execution,
      status: 'Running',
    }]);

    handlers.connectionReady?.();

    await waitFor(() => expect(screen.getByText('Running')).toBeInTheDocument());
  });

  it('renders the latest retry/loopback attempt for a repeated workflow step', async () => {
    vi.mocked(getWorkflowExecutionsByTicket).mockResolvedValue([{
      ...execution,
      status: 'Running',
      currentStepIndex: 0,
      stepExecutions: [
        {
          id: 'first-attempt',
          workflowExecutionId: 'execution-1',
          stepIndex: 0,
          status: 'Completed',
          startedAt: '2026-01-01T00:00:00Z',
        },
        {
          id: 'loopback-attempt',
          workflowExecutionId: 'execution-1',
          stepIndex: 0,
          status: 'Running',
          startedAt: '2026-01-01T00:01:00Z',
        },
      ],
    }]);

    render(<WorkflowExecutionView ticketId="ticket-1" workflowDefinitionId="definition-1" />);

    const repeatedStep = (await screen.findByText('Completed agent')).parentElement?.parentElement;
    expect(repeatedStep).toHaveClass('text-blue-400');
    expect(repeatedStep?.querySelector('svg.lucide-loader-circle')).not.toBeNull();
  });
});
