import { render, screen } from '@testing-library/react';
import { type NodeProps } from '@xyflow/react';
import { describe, expect, it, vi } from 'vitest';
import ExecutionApprovalNode from '../ExecutionApprovalNode';

vi.mock('@xyflow/react', () => ({
  Handle: ({ id, style }: { id?: string; style?: React.CSSProperties }) => (
    <div data-testid={`handle-${id ?? 'target'}`} style={style} />
  ),
  Position: { Top: 'top', Bottom: 'bottom' },
}));

const renderNode = (state: 'pending' | 'waiting' | 'completed' = 'pending', selected = false) => {
  const props = {
    id: 'step-approval',
    type: 'execApproval',
    data: {
      step: {
        id: 'approval',
        workflowDefinitionId: 'workflow-1',
        order: 0,
        agentName: '',
        passPreviousOutput: false,
        systemTools: [],
        stepType: 'HumanApproval',
      },
      state,
    },
    selected,
    draggable: false,
    selectable: true,
    deletable: false,
    isConnectable: false,
    dragging: false,
    zIndex: 1,
    xPos: 0,
    yPos: 0,
    positionAbsoluteX: 0,
    positionAbsoluteY: 0,
  } as NodeProps;

  return render(<ExecutionApprovalNode {...props} />);
};

describe('ExecutionApprovalNode', () => {
  it('uses the workflow builder violet identity with distinct approve/reject handles', () => {
    const { container } = renderNode();
    const node = container.firstElementChild as HTMLElement;
    const accent = node.firstElementChild as HTMLElement;

    expect(screen.getByText('Human approval')).toBeInTheDocument();
    expect(node.style.border).toContain('rgba(147, 51, 234, 0.32)');
    expect(accent.style.background).toBe('rgb(147, 51, 234)');
    expect(screen.getByTestId('handle-approve')).toHaveStyle({ borderColor: 'rgb(16, 185, 129)' });
    expect(screen.getByTestId('handle-reject')).toHaveStyle({ borderColor: 'rgb(239, 68, 68)' });
  });

  it('highlights selection in violet and keeps the waiting state visible', () => {
    const { container } = renderNode('waiting', true);
    const node = container.firstElementChild as HTMLElement;

    expect(node.style.border).toContain('rgb(147, 51, 234)');
    expect(node.style.boxShadow).toContain('rgba(147,51,234,0.2)');
    expect(screen.getByLabelText('Approval status: waiting')).toBeInTheDocument();
    expect(screen.getByText('Awaiting decision')).toBeInTheDocument();
  });
});
