import React from 'react';
import { act, render, screen } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { WorkflowDefinition, WorkflowExecution, WorkflowStep } from '../../../../types';
import WorkflowExecutionCanvas, { applyExecutionState } from '../WorkflowExecutionCanvas';
import { buildExecutionGraph } from '../../../../utils/workflowGraphLayout';

const { fitView, updateNodeInternals } = vi.hoisted(() => ({
  fitView: vi.fn(),
  updateNodeInternals: vi.fn(),
}));

vi.mock('@xyflow/react', async () => {
  const react = await import('react');
  return {
    ReactFlow: ({
      nodes,
      children,
    }: {
      nodes: Array<{ id: string; data: Record<string, unknown> }>;
      children: React.ReactNode;
    }) => {
      return react.createElement(
        'div',
        { 'data-testid': 'react-flow' },
        [
          ...nodes.map(node => react.createElement(
            'span',
            { key: node.id, 'data-node-id': node.id },
            `${node.id}:${String(node.data.state ?? 'pending')}`,
          )),
          children,
        ],
      );
    },
    ReactFlowProvider: ({ children }: { children: React.ReactNode }) => children,
    Background: () => null,
    BackgroundVariant: { Dots: 'dots' },
    Controls: () => null,
    Handle: () => null,
    MarkerType: { ArrowClosed: 'arrowclosed' },
    Position: { Bottom: 'bottom', Top: 'top' },
    useReactFlow: () => ({ fitView }),
    useUpdateNodeInternals: () => updateNodeInternals,
  };
});

const definition: WorkflowDefinition = {
  id: 'definition-1',
  workspaceId: 'workspace-1',
  name: 'Test workflow',
  createdAt: '2026-01-01T00:00:00Z',
  steps: [
    {
      id: 'agent',
      workflowDefinitionId: 'definition-1',
      order: 0,
      agentId: 'agent-1',
      agentName: 'Agent Alpha',
      passPreviousOutput: false,
      systemTools: [],
    },
  ],
};

const makeExecution = (stepStatus: 'Running' | 'Completed'): WorkflowExecution => ({
  id: 'execution-1',
  workflowDefinitionId: 'definition-1',
  ticketId: 'ticket-1',
  workspaceId: 'workspace-1',
  status: stepStatus === 'Running' ? 'Running' : 'Completed',
  currentStepIndex: 0,
  startedAt: '2026-01-01T00:00:00Z',
  stepExecutions: [
    {
      id: 'agent-attempt',
      workflowExecutionId: 'execution-1',
      stepIndex: 0,
      jobId: 'agent-job',
      status: stepStatus,
      startedAt: '2026-01-01T00:00:00Z',
      completedAt: stepStatus === 'Completed' ? '2026-01-01T00:01:00Z' : null,
    },
  ],
});

describe('WorkflowExecutionCanvas', () => {
  beforeEach(() => {
    vi.useFakeTimers();
    fitView.mockClear();
    updateNodeInternals.mockClear();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  it('preserves the viewport and graph when a selected agent completes', () => {
    const { rerender } = render(
      <WorkflowExecutionCanvas
        definition={definition}
        execution={makeExecution('Running')}
      />,
    );

    act(() => vi.advanceTimersByTime(130));
    fitView.mockClear();
    rerender(
      <WorkflowExecutionCanvas
        definition={definition}
        execution={makeExecution('Completed')}
      />,
    );
    act(() => vi.advanceTimersByTime(130));

    expect(screen.getByText('step-agent:completed')).toBeInTheDocument();
    expect(screen.getByText('start:pending')).toBeInTheDocument();
    expect(screen.getByText('end-default:pending')).toBeInTheDocument();
    expect(fitView).not.toHaveBeenCalled();
  });

  it('keeps both condition branches in the graph and marks the untaken branch skipped', () => {
    const branchSteps: WorkflowStep[] = [
      {
        id: 'condition',
        workflowDefinitionId: 'definition-1',
        order: 0,
        agentName: 'Condition',
        passPreviousOutput: false,
        systemTools: [],
        stepType: 'Condition',
        trueNextStepId: 'api-agent',
        falseNextStepId: 'cli-agent',
      },
      {
        id: 'api-agent',
        workflowDefinitionId: 'definition-1',
        order: 1,
        agentName: 'API Agent',
        passPreviousOutput: false,
        systemTools: [],
      },
      {
        id: 'cli-agent',
        workflowDefinitionId: 'definition-1',
        order: 2,
        agentName: 'CLI Agent',
        passPreviousOutput: false,
        systemTools: [],
      },
    ];
    const branchExecution: WorkflowExecution = {
      ...makeExecution('Running'),
      stepExecutions: [
        {
          id: 'condition-attempt',
          workflowExecutionId: 'execution-1',
          stepIndex: 0,
          status: 'Completed',
          startedAt: '2026-01-01T00:00:00Z',
          output: 'false',
        },
        {
          id: 'cli-agent-attempt',
          workflowExecutionId: 'execution-1',
          stepIndex: 2,
          status: 'Running',
          startedAt: '2026-01-01T00:00:01Z',
        },
      ],
    };
    const { nodes, edges } = buildExecutionGraph(branchSteps);
    const result = applyExecutionState(nodes, edges, branchSteps, branchExecution);
    const nodeStates = new Map(
      result.nodes.map(node => [node.id, (node.data as { state?: string }).state]),
    );

    expect(nodeStates.get('step-condition')).toBe('completed');
    expect(nodeStates.get('step-api-agent')).toBe('skipped');
    expect(nodeStates.get('step-cli-agent')).toBe('running');
  });

  it('marks unfinished and never-started nodes cancelled while preserving completed nodes', () => {
    const cancelledDefinition: WorkflowDefinition = {
      ...definition,
      steps: [
        ...definition.steps,
        {
          id: 'waiting-agent',
          workflowDefinitionId: 'definition-1',
          order: 1,
          agentId: 'agent-2',
          agentName: 'Agent Beta',
          passPreviousOutput: false,
          systemTools: [],
        },
        {
          id: 'unstarted-agent',
          workflowDefinitionId: 'definition-1',
          order: 2,
          agentId: 'agent-3',
          agentName: 'Agent Gamma',
          passPreviousOutput: false,
          systemTools: [],
        },
      ],
    };
    const cancelledExecution: WorkflowExecution = {
      ...makeExecution('Completed'),
      status: 'Cancelled',
      stepExecutions: [
        ...makeExecution('Completed').stepExecutions,
        {
          id: 'waiting-attempt',
          workflowExecutionId: 'execution-1',
          stepIndex: 1,
          status: 'WaitingForInput',
          startedAt: '2026-01-01T00:01:00Z',
        },
      ],
    };

    render(
      <WorkflowExecutionCanvas
        definition={cancelledDefinition}
        execution={cancelledExecution}
      />,
    );

    expect(screen.getByText('step-agent:completed')).toBeInTheDocument();
    expect(screen.getByText('step-waiting-agent:cancelled')).toBeInTheDocument();
    expect(screen.getByText('step-unstarted-agent:cancelled')).toBeInTheDocument();
  });

  it('preserves the viewport during ordinary execution updates', () => {
    const { rerender } = render(
      <WorkflowExecutionCanvas
        definition={definition}
        execution={makeExecution('Running')}
      />,
    );

    act(() => vi.advanceTimersByTime(60));
    fitView.mockClear();

    rerender(
      <WorkflowExecutionCanvas
        definition={definition}
        execution={makeExecution('Running')}
      />,
    );
    act(() => vi.advanceTimersByTime(60));

    expect(fitView).not.toHaveBeenCalled();
  });
});
