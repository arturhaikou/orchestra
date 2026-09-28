import Dagre from '@dagrejs/dagre';
import { type Node, type Edge, MarkerType, Position } from '@xyflow/react';
import { WorkflowStep } from '../types';

export const STEP_W    = 240;
export const PILL_W    = 160;
export const NODE_Y_GAP = 140;
export const PILL_X_OFF = (STEP_W - PILL_W) / 2;

export const INDIGO  = '#6366f1';
export const EMERALD = '#10b981';
export const RED     = '#ef4444';
export const AMBER   = '#f59e0b';
export const ROUTE_GAP = 28;
export const ROUTE_RADIUS = 10;

export interface GraphPoint {
  x: number;
  y: number;
}

export interface GraphRect {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

export interface OrthogonalRouteOptions {
  sourcePosition?: Position;
  targetPosition?: Position;
  obstacles?: GraphRect[];
  gap?: number;
  radius?: number;
}

function intersectsSegment(a: GraphPoint, b: GraphPoint, rect: GraphRect): boolean {
  if (a.x === b.x) {
    const xInRect = a.x > rect.left && a.x < rect.right;
    const minY = Math.min(a.y, b.y);
    const maxY = Math.max(a.y, b.y);
    return xInRect && maxY > rect.top && minY < rect.bottom;
  }

  const yInRect = a.y > rect.top && a.y < rect.bottom;
  const minX = Math.min(a.x, b.x);
  const maxX = Math.max(a.x, b.x);
  return yInRect && maxX > rect.left && minX < rect.right;
}

function routeIsClear(points: GraphPoint[], obstacles: GraphRect[]): boolean {
  return points.slice(1).every((point, index) =>
    !obstacles.some(rect => intersectsSegment(points[index], point, rect)),
  );
}

function roundedPath(points: GraphPoint[], radius: number): string {
  if (points.length < 2) return '';
  let path = `M ${points[0].x},${points[0].y}`;

  for (let i = 1; i < points.length; i++) {
    const previous = points[i - 1];
    const current = points[i];
    const next = points[i + 1];
    if (!next) {
      path += ` L ${current.x},${current.y}`;
      continue;
    }

    const incomingLength = Math.abs(current.x - previous.x) + Math.abs(current.y - previous.y);
    const outgoingLength = Math.abs(next.x - current.x) + Math.abs(next.y - current.y);
    const cornerRadius = Math.min(radius, incomingLength / 2, outgoingLength / 2);
    const beforeCorner = {
      x: current.x + Math.sign(previous.x - current.x) * cornerRadius,
      y: current.y + Math.sign(previous.y - current.y) * cornerRadius,
    };
    const afterCorner = {
      x: current.x + Math.sign(next.x - current.x) * cornerRadius,
      y: current.y + Math.sign(next.y - current.y) * cornerRadius,
    };
    path += ` L ${beforeCorner.x},${beforeCorner.y} Q ${current.x},${current.y} ${afterCorner.x},${afterCorner.y}`;
  }

  return path;
}

export function getOrthogonalRoute(
  source: GraphPoint,
  target: GraphPoint,
  options: OrthogonalRouteOptions = {},
): string {
  const obstacles = options.obstacles ?? [];
  const gap = options.gap ?? ROUTE_GAP;
  const radius = options.radius ?? ROUTE_RADIUS;
  const isBackward = target.y <= source.y + 1;
  const candidates: GraphPoint[][] = [];

  if (!isBackward) {
    const midpointY = source.y + (target.y - source.y) / 2;
    candidates.push([
      source,
      { x: source.x, y: midpointY },
      { x: target.x, y: midpointY },
      target,
    ]);

    const lowestObstacle = obstacles.reduce((value, rect) => Math.max(value, rect.bottom), midpointY);
    candidates.push([
      source,
      { x: source.x, y: lowestObstacle + gap },
      { x: target.x, y: lowestObstacle + gap },
      target,
    ]);
  }

  const leftChannel = Math.min(source.x, target.x, ...obstacles.map(rect => rect.left)) - gap;
  const rightChannel = Math.max(source.x, target.x, ...obstacles.map(rect => rect.right)) + gap;
  for (const channelX of [leftChannel, rightChannel]) {
    candidates.push([
      source,
      { x: channelX, y: source.y },
      { x: channelX, y: target.y },
      target,
    ]);
  }

  const selected = candidates.find(points => routeIsClear(points, obstacles)) ?? candidates[0];
  return roundedPath(selected, radius);
}

export function computeAutoLayout(nodes: Node[], edges: Edge[]): Map<string, { x: number; y: number }> {
  const g = new Dagre.graphlib.Graph().setDefaultEdgeLabel(() => ({}));
  g.setGraph({ rankdir: 'TB', nodesep: 60, ranksep: 80 });

  nodes.forEach(n => {
    const isPill = n.type === 'startNode' || n.type === 'endNode';
    const isCond = n.type === 'condition' || n.type === 'execCondition' || n.type === 'execApproval';
    const w = isPill ? PILL_W : isCond ? 210 : STEP_W;
    const h = isPill ? 38     : isCond ? 80  : 72;
    g.setNode(n.id, { width: w, height: h });
  });

  edges.forEach(e => { try { g.setEdge(e.source, e.target); } catch { /* skip invalid */ } });
  Dagre.layout(g);

  const out = new Map<string, { x: number; y: number }>();
  nodes.forEach(n => {
    const nd = g.node(n.id);
    if (nd?.x != null) out.set(n.id, { x: nd.x - nd.width / 2, y: nd.y - nd.height / 2 });
  });
  return out;
}

function makeEdge(id: string, source: string, target: string, sourceHandle?: string): Edge {
  return {
    id,
    source,
    target,
    sourceHandle: sourceHandle ?? null,
    type: 'execEdge',
    markerEnd: { type: MarkerType.ArrowClosed, width: 16, height: 16, color: INDIGO },
    style: { stroke: 'rgba(99,102,241,0.45)', strokeWidth: 2 },
    data: {},
  };
}

export interface ExecEdgeData extends Record<string, unknown> {
  conditionHandle?: 'true' | 'false';
  approvalHandle?: 'approve' | 'reject';
}

export function buildExecutionGraph(steps: WorkflowStep[]): { nodes: Node[]; edges: Edge[] } {
  if (steps.length === 0) {
    const nodes: Node[] = [
      {
        id: 'start',
        type: 'startNode',
        position: { x: PILL_X_OFF, y: 0 },
        width: PILL_W,
        height: 38,
        data: {},
        selectable: false,
      },
      {
        id: 'end-default',
        type: 'endNode',
        position: { x: PILL_X_OFF, y: NODE_Y_GAP },
        width: PILL_W,
        height: 38,
        data: {},
        selectable: false,
      },
    ];
    return { nodes, edges: [makeEdge('e-start-end', 'start', 'end-default')] };
  }

  const nodes: Node[] = [
    {
      id: 'start',
      type: 'startNode',
      position: { x: PILL_X_OFF, y: 0 },
      width: PILL_W,
      height: 38,
      data: {},
      selectable: false,
    },
  ];
  const edges: Edge[] = [];
  const stepIdSet = new Set(steps.map(s => s.id));
  const sortedSteps = [...steps].sort((a, b) => a.order - b.order);
  const baseY = 120 + steps.length * NODE_Y_GAP;

  steps.forEach((step, i) => {
    const nodeId = `step-${step.id}`;
    nodes.push({
      id: nodeId,
      type: step.stepType === 'Condition'
        ? 'execCondition'
        : step.stepType === 'HumanApproval'
          ? 'execApproval'
          : 'execAgent',
      position: { x: 0, y: 120 + i * NODE_Y_GAP },
      width: step.stepType === 'Condition' || step.stepType === 'HumanApproval' ? 210 : STEP_W,
      height: step.stepType === 'Condition' || step.stepType === 'HumanApproval' ? 80 : 72,
      data: { step },
    });
  });

  const isLegacyLinear = steps.every(
    s => !s.trueNextStepId && !s.falseNextStepId && s.stepType !== 'Condition' && s.stepType !== 'HumanApproval'
  );

  if (isLegacyLinear) {
    const endId = 'end-default';
    nodes.push({
      id: endId,
      type: 'endNode',
      position: { x: PILL_X_OFF, y: baseY },
      width: PILL_W,
      height: 38,
      data: {},
      selectable: false,
    });
    sortedSteps.forEach((step, i) => {
      const cur  = `step-${step.id}`;
      const prev = i === 0 ? 'start' : `step-${sortedSteps[i - 1].id}`;
      edges.push(makeEdge(`e-${prev}-${step.id}`, prev, cur));
    });
    const lastId = `step-${sortedSteps[sortedSteps.length - 1].id}`;
    edges.push(makeEdge(`e-${lastId}-end`, lastId, endId));
  } else {
    edges.push(makeEdge(`e-start-${sortedSteps[0].id}`, 'start', `step-${sortedSteps[0].id}`));

    steps.forEach((step, i) => {
      const nodeId = `step-${step.id}`;
      if (step.stepType === 'Condition') {
        const trueResolved  = !!(step.trueNextStepId  && stepIdSet.has(step.trueNextStepId));
        const falseResolved = !!(step.falseNextStepId && stepIdSet.has(step.falseNextStepId));
        const trueTarget  = trueResolved  ? `step-${step.trueNextStepId}`  : `end-${step.id}-true`;
        const falseTarget = falseResolved ? `step-${step.falseNextStepId}` : `end-${step.id}-false`;

        if (!trueResolved) nodes.push({
          id: `end-${step.id}-true`,
          type: 'endNode',
          position: { x: i * 60, y: baseY },
          width: PILL_W,
          height: 38,
          data: {},
          selectable: false,
        });
        if (!falseResolved) nodes.push({
          id: `end-${step.id}-false`,
          type: 'endNode',
          position: { x: i * 60 - 80, y: baseY },
          width: PILL_W,
          height: 38,
          data: {},
          selectable: false,
        });

        edges.push({ ...makeEdge(`e-${step.id}-true`,  nodeId, trueTarget,  'true'),  data: { conditionHandle: 'true'  } as ExecEdgeData });
        edges.push({ ...makeEdge(`e-${step.id}-false`, nodeId, falseTarget, 'false'), data: { conditionHandle: 'false' } as ExecEdgeData });
      } else if (step.stepType === 'HumanApproval') {
        const nextStepInOrder = sortedSteps.find(candidate => candidate.order > step.order);
        const approveTargetId = step.trueNextStepId
          ? (stepIdSet.has(step.trueNextStepId) ? `step-${step.trueNextStepId}` : `end-${step.id}-approve`)
          : nextStepInOrder ? `step-${nextStepInOrder.id}` : `end-${step.id}-approve`;
        const rejectTargetId = step.falseNextStepId
          ? (stepIdSet.has(step.falseNextStepId) ? `step-${step.falseNextStepId}` : `end-${step.id}-reject`)
          : `end-${step.id}-reject`;

        if (approveTargetId.startsWith('end-')) {
          nodes.push({
            id: approveTargetId,
            type: 'endNode',
            position: { x: i * 60, y: baseY },
            width: PILL_W,
            height: 38,
            data: {},
            selectable: false,
          });
        }
        if (rejectTargetId.startsWith('end-')) {
          nodes.push({
            id: rejectTargetId,
            type: 'endNode',
            position: { x: i * 60 - 80, y: baseY },
            width: PILL_W,
            height: 38,
            data: {},
            selectable: false,
          });
        }

        edges.push({
          ...makeEdge(`e-${step.id}-approve`, nodeId, approveTargetId, 'approve'),
          data: { approvalHandle: 'approve' } as ExecEdgeData,
        });
        edges.push({
          ...makeEdge(`e-${step.id}-reject`, nodeId, rejectTargetId, 'reject'),
          data: { approvalHandle: 'reject' } as ExecEdgeData,
        });
      } else {
        const nextResolved = !!(step.trueNextStepId && stepIdSet.has(step.trueNextStepId));
        const nextTarget   = nextResolved ? `step-${step.trueNextStepId}` : `end-${step.id}`;
        if (!nextResolved) nodes.push({
          id: `end-${step.id}`,
          type: 'endNode',
          position: { x: PILL_X_OFF, y: baseY },
          width: PILL_W,
          height: 38,
          data: {},
          selectable: false,
        });
        edges.push(makeEdge(`e-${step.id}-next`, nodeId, nextTarget));
      }
    });
  }

  const layout = computeAutoLayout(nodes, edges);
  const layoutedNodes = nodes.map(n => {
    const pos = layout.get(n.id);
    return pos ? { ...n, position: pos } : n;
  });

  return { nodes: layoutedNodes, edges };
}
