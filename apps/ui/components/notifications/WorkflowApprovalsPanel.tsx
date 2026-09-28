import React, { useState, useEffect } from 'react';
import { X, Clock } from 'lucide-react';
import { WorkflowApprovalRequest, getApprovalById, ApprovalDetail } from '../../services/workflowApprovalService';
import WorkflowApprovalModal from './WorkflowApprovalModal';

interface Props {
  approvals: WorkflowApprovalRequest[];
  onApprovalHandled: (approvalId: string) => void;
  onClose: () => void;
  position?: { top: number; right: number };
}

const WorkflowApprovalsPanel: React.FC<Props> = ({ approvals, onApprovalHandled, onClose, position = { top: 0, right: 0 } }) => {
  const [selectedApprovalId, setSelectedApprovalId] = useState<string | null>(null);
  const [selectedApprovalDetail, setSelectedApprovalDetail] = useState<ApprovalDetail | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!selectedApprovalId) {
      setSelectedApprovalDetail(null);
      return;
    }

    const loadApprovalDetail = async () => {
      setIsLoading(true);
      setError(null);
      try {
        const detail = await getApprovalById(selectedApprovalId);
        setSelectedApprovalDetail(detail);
      } catch (err) {
        setError(err instanceof Error ? err.message : 'Failed to load approval');
      } finally {
        setIsLoading(false);
      }
    };

    loadApprovalDetail();
  }, [selectedApprovalId]);

  const byWorkspace = approvals.reduce<Record<string, { name: string; items: WorkflowApprovalRequest[] }>>(
    (acc, a) => {
      if (!acc[a.workspaceId]) {
        acc[a.workspaceId] = { name: a.workspaceName, items: [] };
      }
      acc[a.workspaceId].items.push(a);
      return acc;
    },
    {}
  );

  const handleApprovalSubmitted = () => {
    if (selectedApprovalId) {
      onApprovalHandled(selectedApprovalId);
    }
    setSelectedApprovalId(null);
  };

  return (
    <>
      <div
        className="fixed w-96 bg-surface border border-border rounded-lg shadow-lg z-50 overflow-hidden"
        style={{
          top: `${position.top}px`,
          right: `${position.right}px`
        }}
      >
        <div className="flex items-center justify-between px-4 py-3 border-b border-border">
          <h3 className="text-sm font-bold text-text">
            Workflow Approvals
            {approvals.length > 0 && (
              <span className="ml-2 text-xs font-normal text-textMuted">({approvals.length} pending)</span>
            )}
          </h3>
          <button
            onClick={onClose}
            className="text-textMuted hover:text-text p-1 rounded hover:bg-surfaceHighlight transition-colors"
            aria-label="Close panel"
          >
            <X className="w-4 h-4" />
          </button>
        </div>

        <div className="max-h-[70vh] overflow-y-auto">
          {approvals.length === 0 ? (
            <div className="p-8 text-center">
              <p className="text-sm text-textMuted">No pending approvals</p>
            </div>
          ) : (
            Object.entries(byWorkspace).map(([wsId, { name, items }]) => (
              <div key={wsId}>
                <div className="px-4 py-2 bg-background/50 border-b border-border">
                  <span className="text-xs font-semibold text-textMuted uppercase tracking-wide">{name}</span>
                </div>
                {items.map(a => (
                  <div
                    key={a.approvalRequestId}
                    className="px-4 py-3 border-b border-border last:border-b-0 hover:bg-surfaceHighlight transition-colors"
                  >
                    <div className="flex items-start justify-between gap-3">
                      <div className="flex-1 min-w-0">
                        <div className="flex items-center gap-1.5 mb-0.5">
                          <Clock className="w-3 h-3 text-accent-yellow" />
                          <p className="text-xs text-textMuted">Awaiting approval</p>
                        </div>
                        {a.ticketTitle && (
                          <p className="text-xs text-primary truncate mb-1">{a.ticketTitle}</p>
                        )}
                        <p className="text-xs text-textMuted">
                          {new Date(a.createdAt).toLocaleDateString()} {new Date(a.createdAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' })}
                        </p>
                      </div>
                      <button
                        onClick={() => setSelectedApprovalId(a.approvalRequestId)}
                        disabled={isLoading && selectedApprovalId === a.approvalRequestId}
                        className="px-3 py-1.5 text-xs font-medium bg-primary hover:bg-primaryHover text-white rounded transition-colors whitespace-nowrap flex-shrink-0 disabled:opacity-50 disabled:cursor-not-allowed"
                      >
                        Review
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            ))
          )}
        </div>
      </div>

      {selectedApprovalDetail && (
        <WorkflowApprovalModal
          approval={selectedApprovalDetail}
          ticketTitle={approvals.find(a => a.approvalRequestId === selectedApprovalId)?.ticketTitle}
          onClose={() => setSelectedApprovalId(null)}
          onApprovalSubmitted={handleApprovalSubmitted}
        />
      )}
    </>
  );
};

export default WorkflowApprovalsPanel;
