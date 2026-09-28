import { getToken } from './authService';

const API_URL = import.meta.env.VITE_API_URL;

const getAuthHeaders = () => ({
  'Content-Type': 'application/json',
  'Authorization': `Bearer ${getToken() || ''}`
});

export interface WorkflowApprovalRequest {
  approvalRequestId: string;
  workspaceId: string;
  workspaceName: string;
  executionId: string;
  ticketId: string;
  ticketTitle: string;
  previousStepOutput: string;
  createdAt: string;
}

export interface ApprovalDetail {
  id: string;
  workflowExecutionId: string;
  stepExecutionId: string;
  workspaceId: string;
  previousStepOutput: string;
  humanNotes?: string;
  status: 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
  createdAt: string;
  decidedAt?: string;
}

export const getGlobalPendingApprovals = async (): Promise<WorkflowApprovalRequest[]> => {
  const response = await fetch(`${API_URL}/v1/workflow-approvals/global-pending`, {
    headers: getAuthHeaders(),
  });

  if (!response.ok) {
    throw new Error(`Failed to fetch pending approvals: ${response.statusText}`);
  }

  return response.json();
};

export const getApprovalById = async (approvalRequestId: string): Promise<ApprovalDetail> => {
  const response = await fetch(`${API_URL}/v1/workflow-approvals/${approvalRequestId}`, {
    headers: getAuthHeaders(),
  });

  if (!response.ok) {
    throw new Error(`Failed to fetch approval: ${response.statusText}`);
  }

  return response.json();
};

export const submitApprovalDecision = async (
  approvalRequestId: string,
  decision: 'Approve' | 'Reject' | 'Cancel',
  humanNotes?: string,
): Promise<void> => {
  const response = await fetch(`${API_URL}/v1/workflow-approvals/${approvalRequestId}/decision`, {
    method: 'POST',
    headers: getAuthHeaders(),
    body: JSON.stringify({ decision, ...(humanNotes ? { humanNotes } : {}) }),
  });

  if (!response.ok) {
    const error = await response.text();
    throw new Error(`Failed to submit approval decision: ${error}`);
  }
};

export interface GlobalWorkflowApprovalEvent {
  workspaceId: string;
  workspaceName: string;
  approvalRequestId: string;
  executionId: string;
  ticketId: string;
  ticketTitle: string;
  previousStepOutput: string;
  previousStepName: string;
  createdAt: string;
}
