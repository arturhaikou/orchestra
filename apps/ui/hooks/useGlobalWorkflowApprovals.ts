import { useEffect, useState, useCallback, useRef } from 'react';
import { WorkflowApprovalRequest, getGlobalPendingApprovals, GlobalWorkflowApprovalEvent } from '../services/workflowApprovalService';
import { onConnectionReady, onGlobalWorkflowApprovalRequested, onGlobalWorkflowApprovalResolved } from '../services/signalRService';

export function useGlobalWorkflowApprovals() {
  const [approvals, setApprovals] = useState<WorkflowApprovalRequest[]>([]);
  const fetchRequestId = useRef(0);
  const changeVersion = useRef(0);

  const fetchInitial = useCallback(async () => {
    const requestId = ++fetchRequestId.current;
    const versionAtStart = changeVersion.current;
    try {
      const data = await getGlobalPendingApprovals();
      if (requestId === fetchRequestId.current && versionAtStart === changeVersion.current) {
        setApprovals(data);
      }
    } catch (error) {
      console.error('Failed to load pending workflow approvals:', error);
    }
  }, []);

  useEffect(() => {
    fetchInitial();
  }, [fetchInitial]);

  useEffect(() => onConnectionReady(fetchInitial), [fetchInitial]);

  useEffect(() => {
    const unsubscribe = onGlobalWorkflowApprovalRequested((event: GlobalWorkflowApprovalEvent) => {
      changeVersion.current += 1;
      const newApproval: WorkflowApprovalRequest = {
        approvalRequestId: event.approvalRequestId,
        workspaceId: event.workspaceId,
        workspaceName: event.workspaceName,
        executionId: event.executionId,
        ticketId: event.ticketId,
        ticketTitle: event.ticketTitle,
        previousStepOutput: event.previousStepOutput,
        createdAt: event.createdAt,
      };
      setApprovals(prev => {
        if (prev.some(a => a.approvalRequestId === event.approvalRequestId)) return prev;
        return [newApproval, ...prev];
      });
    });
    return unsubscribe;
  }, []);

  const removeApproval = useCallback((approvalRequestId: string) => {
    changeVersion.current += 1;
    setApprovals(prev => prev.filter(a => a.approvalRequestId !== approvalRequestId));
  }, []);

  useEffect(() => {
    const unsubscribe = onGlobalWorkflowApprovalResolved((event) => {
      removeApproval(event.approvalRequestId);
    });
    return unsubscribe;
  }, [removeApproval]);

  return { approvals, totalCount: approvals.length, removeApproval };
}
