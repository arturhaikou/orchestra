import { useEffect, useState, useCallback, useRef } from 'react';
import { GlobalAgentQuestion } from '../types';
import { getGlobalPendingQuestions, onQuestionAnswered, onQuestionsRefreshNeeded } from '../services/agentQuestionService';
import { onConnectionReady, onGlobalAgentQuestionAsked, onGlobalAgentQuestionResolved, onWorkflowExecutionStatusChanged, onJobStatusChanged, GlobalAgentQuestionEvent } from '../services/signalRService';

export function useGlobalAgentQuestions() {
  const [questions, setQuestions] = useState<GlobalAgentQuestion[]>([]);
  const fetchRequestId = useRef(0);
  const changeVersion = useRef(0);

  const fetchInitial = useCallback(async () => {
    const requestId = ++fetchRequestId.current;
    const versionAtStart = changeVersion.current;
    try {
      const data = await getGlobalPendingQuestions();
      if (requestId === fetchRequestId.current && versionAtStart === changeVersion.current) {
        setQuestions(data);
      }
    } catch (error) {
      console.error('Failed to load pending agent questions:', error);
    }
  }, []);

  useEffect(() => {
    fetchInitial();
  }, [fetchInitial]);

  useEffect(() => onConnectionReady(fetchInitial), [fetchInitial]);

  useEffect(() => {
    const unsub = onGlobalAgentQuestionAsked((event: GlobalAgentQuestionEvent) => {
      changeVersion.current += 1;
      const newQuestion: GlobalAgentQuestion = {
        workspaceId: event.workspaceId,
        workspaceName: event.workspaceName,
        questionId: event.questionId,
        ticketId: event.ticketId,
        ticketTitle: event.ticketTitle,
        agentName: event.agentName,
        questionsJson: event.questionsJson,
        createdAt: event.createdAt,
      };
      setQuestions(prev => {
        if (prev.some(q => q.questionId === event.questionId)) return prev;
        return [newQuestion, ...prev];
      });
    });
    return unsub;
  }, []);

  const removeQuestion = useCallback((questionId: string) => {
    changeVersion.current += 1;
    setQuestions(prev => prev.filter(q => q.questionId !== questionId));
  }, []);

  useEffect(() => {
    const unsub = onGlobalAgentQuestionResolved((event) => {
      removeQuestion(event.questionId);
    });
    return unsub;
  }, [removeQuestion]);

  useEffect(() => {
    return onQuestionAnswered(removeQuestion);
  }, [removeQuestion]);

  useEffect(() => {
    return onQuestionsRefreshNeeded(() => fetchInitial());
  }, [fetchInitial]);

  useEffect(() => {
    return onWorkflowExecutionStatusChanged((event) => {
      if (event.status === 'Cancelled') fetchInitial();
    });
  }, [fetchInitial]);

  useEffect(() => {
    return onJobStatusChanged((data) => {
      if (data.newStatus === 'Cancelled') fetchInitial();
    });
  }, [fetchInitial]);

  return { questions, totalCount: questions.length, removeQuestion };
}
