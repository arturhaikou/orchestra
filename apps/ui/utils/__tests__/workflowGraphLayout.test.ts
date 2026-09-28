import { WorkflowStep } from '../../types';
import { buildExecutionGraph, getOrthogonalRoute } from '../workflowGraphLayout';

const makeStep = (
  id: string,
  order: number,
  stepType: WorkflowStep['stepType'],
  routing: Pick<WorkflowStep, 'trueNextStepId' | 'falseNextStepId'> = {},
): WorkflowStep => ({
  id,
  workflowDefinitionId: 'workflow-1',
  order,
  agentName: stepType === 'HumanApproval' ? '' : `Agent ${order + 1}`,
  passPreviousOutput: false,
  systemTools: [],
  stepType,
  ...routing,
});

describe('buildExecutionGraph', () => {
  it('uses rounded orthogonal routes that send backward edges through a side channel', () => {
    const route = getOrthogonalRoute(
      { x: 120, y: 320 },
      { x: 120, y: 80 },
      {
        obstacles: [
          { left: 0, top: 100, right: 240, bottom: 172 },
          { left: 0, top: 220, right: 240, bottom: 292 },
        ],
      },
    );

    expect(route).toContain('Q');
    expect(route).toContain('-28');
    expect(route).not.toContain('M 120,320 L 120,80');
  });

  it('renders human approval as a dedicated node with approve and reject routes', () => {
    const steps = [
      makeStep('approval', 0, 'HumanApproval', {
        trueNextStepId: 'approved-step',
        falseNextStepId: 'rejected-step',
      }),
      makeStep('approved-step', 1, 'Agent'),
      makeStep('rejected-step', 2, 'Agent'),
    ];

    const { nodes, edges } = buildExecutionGraph(steps);
    const approvalNode = nodes.find(node => node.id === 'step-approval');
    const approvalEdges = edges.filter(edge => edge.source === 'step-approval');

    expect(approvalNode?.type).toBe('execApproval');
    expect(edges.every(edge => edge.type === 'execEdge')).toBe(true);
    expect(approvalEdges).toEqual(expect.arrayContaining([
      expect.objectContaining({
        sourceHandle: 'approve',
        target: 'step-approved-step',
        data: { approvalHandle: 'approve' },
      }),
      expect.objectContaining({
        sourceHandle: 'reject',
        target: 'step-rejected-step',
        data: { approvalHandle: 'reject' },
      }),
    ]));
  });

  it('provides dimensions for every node before React Flow measures the DOM', () => {
    const { nodes } = buildExecutionGraph([
      makeStep('agent', 0, 'Agent'),
      makeStep('condition', 1, 'Condition'),
      makeStep('approval', 2, 'HumanApproval'),
    ]);

    expect(nodes).toEqual(expect.arrayContaining([
      expect.objectContaining({ id: 'start', width: 160, height: 38 }),
      expect.objectContaining({ id: 'step-agent', width: 240, height: 72 }),
      expect.objectContaining({ id: 'step-condition', width: 210, height: 80 }),
      expect.objectContaining({ id: 'step-approval', width: 210, height: 80 }),
    ]));
    expect(nodes.every(node => node.width && node.height)).toBe(true);
  });

  it('routes an unconfigured approval forward by order and gives rejection an end node', () => {
    const { nodes, edges } = buildExecutionGraph([
      makeStep('next-step', 1, 'Agent'),
      makeStep('approval', 0, 'HumanApproval'),
    ]);

    expect(edges).toEqual(expect.arrayContaining([
      expect.objectContaining({
        source: 'step-approval',
        sourceHandle: 'approve',
        target: 'step-next-step',
      }),
      expect.objectContaining({
        source: 'step-approval',
        sourceHandle: 'reject',
        target: 'end-approval-reject',
      }),
    ]));
    expect(nodes.some(node => node.id === 'end-approval-reject' && node.type === 'endNode')).toBe(true);
  });
});
