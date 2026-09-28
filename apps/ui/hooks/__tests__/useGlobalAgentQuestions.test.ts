import { act, renderHook, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { getGlobalPendingQuestions } from '../../services/agentQuestionService';
import { useGlobalAgentQuestions } from '../useGlobalAgentQuestions';

const handlers = vi.hoisted(() => ({
  connectionReady: undefined as (() => void | Promise<void>) | undefined,
}));

vi.mock('../../services/agentQuestionService', () => ({
  getGlobalPendingQuestions: vi.fn(),
  onQuestionAnswered: vi.fn(() => vi.fn()),
  onQuestionsRefreshNeeded: vi.fn(() => vi.fn()),
}));

vi.mock('../../services/signalRService', () => ({
  onConnectionReady: vi.fn((handler: () => void | Promise<void>) => {
    handlers.connectionReady = handler;
    return vi.fn();
  }),
  onGlobalAgentQuestionAsked: vi.fn(() => vi.fn()),
  onGlobalAgentQuestionResolved: vi.fn(() => vi.fn()),
  onWorkflowExecutionStatusChanged: vi.fn(() => vi.fn()),
  onJobStatusChanged: vi.fn(() => vi.fn()),
}));

describe('useGlobalAgentQuestions', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    handlers.connectionReady = undefined;
  });

  it('reloads persisted questions when the connection becomes ready', async () => {
    const question = {
      workspaceId: 'workspace-1',
      workspaceName: 'Workspace',
      questionId: 'question-1',
      ticketId: 'ticket-1',
      ticketTitle: 'Ticket',
      agentName: 'Agent',
      questionsJson: '[]',
      createdAt: '2026-01-01T00:00:00Z',
    };
    vi.mocked(getGlobalPendingQuestions)
      .mockResolvedValueOnce([])
      .mockResolvedValueOnce([question]);

    const { result } = renderHook(() => useGlobalAgentQuestions());
    await waitFor(() => expect(getGlobalPendingQuestions).toHaveBeenCalledTimes(1));

    await act(async () => {
      await handlers.connectionReady?.();
    });

    await waitFor(() => expect(result.current.questions).toEqual([question]));
    expect(getGlobalPendingQuestions).toHaveBeenCalledTimes(2);
  });
});
