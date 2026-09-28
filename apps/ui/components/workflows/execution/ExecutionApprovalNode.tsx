import React from 'react';
import { Handle, Position, type NodeProps } from '@xyflow/react';
import { Clock, CheckCircle2, XCircle, Loader2, CheckCircle } from 'lucide-react';
import { WorkflowStep } from '../../../types';
import { AMBER, EMERALD, RED } from '../../../utils/workflowGraphLayout';
import { SKIPPED_NODE_OPACITY, type NodeExecutionState } from './ExecutionAgentNode';

const VIOLET = '#9333ea';

export interface ExecApprovalNodeData {
  step: WorkflowStep;
  state?: NodeExecutionState;
  [key: string]: unknown;
}

const STATE_BORDER: Record<NodeExecutionState, string> = {
  pending: 'rgba(147,51,234,0.32)',
  waiting: 'rgba(147,51,234,0.6)',
  running: 'rgba(147,51,234,0.6)',
  completed: 'rgba(147,51,234,0.6)',
  failed: 'rgba(147,51,234,0.6)',
  cancelled: 'rgba(147,51,234,0.24)',
  skipped: 'rgba(147,51,234,0.5)',
};

function StatusIcon({ state }: { state: NodeExecutionState }) {
  switch (state) {
    case 'waiting': return <Clock size={13} color={AMBER} className="shrink-0" />;
    case 'running': return <Loader2 size={13} color={AMBER} className="animate-spin shrink-0" />;
    case 'completed': return <CheckCircle2 size={13} color={EMERALD} className="shrink-0" />;
    case 'failed': return <XCircle size={13} color={RED} className="shrink-0" />;
    case 'cancelled': return <XCircle size={13} color="rgba(156,163,175,0.7)" className="shrink-0" />;
    case 'pending': return <Clock size={13} color="rgba(156,163,175,0.6)" className="shrink-0" />;
    default: return null;
  }
}

const HANDLE_STYLE: React.CSSProperties = {
  width: 10,
  height: 10,
  background: 'white',
  borderRadius: '50%',
  border: `2.5px solid ${VIOLET}`,
};

const ExecutionApprovalNode: React.FC<NodeProps> = ({ data, selected }) => {
  const d = data as ExecApprovalNodeData;
  const state = d.state ?? 'pending';
  const borderColor = selected ? VIOLET : STATE_BORDER[state];
  const text = 'rgb(var(--text))';
  const surface = 'rgb(var(--surface))';

  return (
    <div style={{
      width: 210,
      background: surface,
      borderRadius: 10,
      border: `1.5px solid ${borderColor}`,
      boxShadow: selected
        ? '0 0 0 3px rgba(147,51,234,0.2), 0 8px 24px rgba(0,0,0,0.18)'
        : '0 2px 10px rgba(0,0,0,0.1)',
      overflow: 'visible',
      position: 'relative',
      opacity: state === 'skipped' ? SKIPPED_NODE_OPACITY : 1,
      transition: 'border-color .15s, box-shadow .15s, opacity .15s',
    }}>
      <div style={{
        position: 'absolute',
        left: 0,
        top: 0,
        bottom: 0,
        width: 4,
        background: VIOLET,
        borderRadius: '10px 0 0 10px',
      }} />

      <Handle type="target" position={Position.Top} style={{ ...HANDLE_STYLE, top: -5 }} />

      <div style={{ padding: '12px 12px 10px 18px' }}>
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <div style={{
            width: 28,
            height: 28,
            borderRadius: 7,
            flexShrink: 0,
            background: 'rgba(147,51,234,0.12)',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'center',
          }}>
            <CheckCircle size={14} color={VIOLET} />
          </div>
          <div style={{ flex: 1, minWidth: 0 }}>
            <p style={{ margin: 0, fontSize: 12, fontWeight: 700, color: text }}>Human approval</p>
            <p style={{ margin: '3px 0 0', fontSize: 10, color: 'rgb(var(--text-secondary))' }}>
              {state === 'waiting' ? 'Awaiting decision' : 'Review and decide'}
            </p>
          </div>
          <span aria-label={`Approval status: ${state}`} title={`Approval status: ${state}`}>
            <StatusIcon state={state} />
          </span>
        </div>
      </div>

      <div style={{ display: 'flex', justifyContent: 'space-between', padding: '0 18px 8px', fontSize: 9, fontWeight: 600 }}>
        <span style={{ color: RED }}>Reject</span>
        <span style={{ color: EMERALD }}>Approve</span>
      </div>

      <Handle
        type="source"
        position={Position.Bottom}
        id="reject"
        style={{ ...HANDLE_STYLE, bottom: -5, left: '30%', borderColor: RED }}
      />
      <Handle
        type="source"
        position={Position.Bottom}
        id="approve"
        style={{ ...HANDLE_STYLE, bottom: -5, left: '70%', borderColor: EMERALD }}
      />
    </div>
  );
};

export default ExecutionApprovalNode;
