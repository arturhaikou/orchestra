import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import AgentNotificationsPanel from '../AgentNotificationsPanel';
import WorkflowApprovalsPanel from '../WorkflowApprovalsPanel';

describe('notification panels', () => {
  it('dismisses the pending questions panel from its close control', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();

    render(
      <AgentNotificationsPanel
        questions={[]}
        onQuestionAnswered={vi.fn()}
        onClose={onClose}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Close panel' }));

    expect(onClose).toHaveBeenCalledOnce();
  });

  it('dismisses the pending approvals panel from its close control', async () => {
    const user = userEvent.setup();
    const onClose = vi.fn();

    render(
      <WorkflowApprovalsPanel
        approvals={[]}
        onApprovalHandled={vi.fn()}
        onClose={onClose}
      />,
    );

    await user.click(screen.getByRole('button', { name: 'Close panel' }));

    expect(onClose).toHaveBeenCalledOnce();
  });
});
