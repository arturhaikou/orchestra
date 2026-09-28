import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import WorkflowApprovalModal from '../WorkflowApprovalModal';
import { ApprovalDetail, submitApprovalDecision } from '../../../services/workflowApprovalService';

vi.mock('../../../services/workflowApprovalService', () => ({
  submitApprovalDecision: vi.fn(),
}));

const approval: ApprovalDetail = {
  id: 'approval-1',
  workflowExecutionId: 'execution-1',
  stepExecutionId: 'step-execution-1',
  workspaceId: 'workspace-1',
  previousStepOutput: '## Summary\n\n**Ready for review**',
  status: 'Pending',
  createdAt: '2026-01-01T12:00:00Z',
};

describe('WorkflowApprovalModal', () => {
  const onClose = vi.fn();
  const onApprovalSubmitted = vi.fn();

  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(submitApprovalDecision).mockResolvedValue(undefined);
  });

  it('renders previous-step output as Markdown', () => {
    const { container } = render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    expect(container.querySelector('.prose h2')).toHaveTextContent('Summary');
    expect(container.querySelector('.prose strong')).toHaveTextContent('Ready for review');
  });

  it('removes the redundant Back action and keeps the three workflow decisions', () => {
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    expect(screen.queryByRole('button', { name: 'Back' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel workflow' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Reject' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Approve' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Close modal' })).toBeInTheDocument();
  });

  it('closes without submitting a decision from the close control', async () => {
    const user = userEvent.setup();
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Close modal' }));

    expect(onClose).toHaveBeenCalledOnce();
    expect(submitApprovalDecision).not.toHaveBeenCalled();
  });

  it.each([
    ['Cancel workflow', 'Cancel'],
    ['Reject', 'Reject'],
    ['Approve', 'Approve'],
  ] as const)('submits the %s decision', async (label, decision) => {
    const user = userEvent.setup();
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    await user.click(screen.getByRole('button', { name: label }));

    expect(submitApprovalDecision).toHaveBeenCalledWith(approval.id, decision);
    expect(onApprovalSubmitted).toHaveBeenCalledOnce();
    expect(onClose).toHaveBeenCalledOnce();
  });

  it('submits optional notes with Approve and Reject but not Cancel', async () => {
    const user = userEvent.setup();
    const { unmount } = render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    await user.type(screen.getByLabelText(/Human Notes/), '  Tell the next agent what to check.  ');
    await user.click(screen.getByRole('button', { name: 'Approve' }));

    expect(submitApprovalDecision).toHaveBeenCalledWith(
      approval.id,
      'Approve',
      'Tell the next agent what to check.',
    );

    unmount();
    vi.clearAllMocks();
    vi.mocked(submitApprovalDecision).mockResolvedValue(undefined);
    const rejectedModal = render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );
    await user.type(screen.getByLabelText(/Human Notes/), 'Please revise the earlier work.');
    await user.click(screen.getByRole('button', { name: 'Reject' }));

    expect(submitApprovalDecision).toHaveBeenCalledWith(
      approval.id,
      'Reject',
      'Please revise the earlier work.',
    );

    rejectedModal.unmount();
    vi.clearAllMocks();
    vi.mocked(submitApprovalDecision).mockResolvedValue(undefined);
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );
    await user.type(screen.getByLabelText(/Human Notes/), 'Do not send this on cancel.');
    await user.click(screen.getByRole('button', { name: 'Cancel workflow' }));

    expect(submitApprovalDecision).toHaveBeenCalledWith(approval.id, 'Cancel');
  });

  it('closes after the server accepts a decision without waiting on workflow completion', async () => {
    const user = userEvent.setup();
    let acceptDecision!: () => void;
    vi.mocked(submitApprovalDecision).mockReturnValue(new Promise(resolve => {
      acceptDecision = resolve;
    }));
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Approve' }));

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(onClose).not.toHaveBeenCalled();

    acceptDecision();
    await waitFor(() => {
      expect(onApprovalSubmitted).toHaveBeenCalledOnce();
      expect(onClose).toHaveBeenCalledOnce();
    });
  });

  it('keeps the modal open and displays the error when the decision is rejected', async () => {
    const user = userEvent.setup();
    vi.mocked(submitApprovalDecision).mockRejectedValue(new Error('Decision failed'));
    render(
      <WorkflowApprovalModal
        approval={approval}
        onClose={onClose}
        onApprovalSubmitted={onApprovalSubmitted}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Approve' }));

    expect(await screen.findByText('Decision failed')).toBeInTheDocument();
    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(onApprovalSubmitted).not.toHaveBeenCalled();
    expect(onClose).not.toHaveBeenCalled();
  });
});
