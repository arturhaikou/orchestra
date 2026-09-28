import React, { useState } from 'react';
import { X, AlertCircle, CheckCircle, XCircle, Loader2 } from 'lucide-react';
import { ApprovalDetail, submitApprovalDecision } from '../../services/workflowApprovalService';
import { renderMarkdown } from '../../utils/markdownRenderer';

interface Props {
  approval: ApprovalDetail;
  ticketTitle?: string;
  previousStepName?: string;
  onClose: () => void;
  onApprovalSubmitted: () => void;
}

const WorkflowApprovalModal: React.FC<Props> = ({
  approval,
  ticketTitle,
  previousStepName,
  onClose,
  onApprovalSubmitted,
}) => {
  const [submittingDecision, setSubmittingDecision] = useState<'Approve' | 'Reject' | 'Cancel' | null>(null);
  const [humanNotes, setHumanNotes] = useState('');
  const [error, setError] = useState<string | null>(null);
  const isSubmitting = submittingDecision !== null;

  const handleDecision = async (decision: 'Approve' | 'Reject' | 'Cancel') => {
    setSubmittingDecision(decision);
    setError(null);
    try {
      const notes = humanNotes.trim();
      if (decision === 'Cancel' || !notes) {
        await submitApprovalDecision(approval.id, decision);
      } else {
        await submitApprovalDecision(approval.id, decision, notes);
      }
      onApprovalSubmitted();
      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to submit decision');
    } finally {
      setSubmittingDecision(null);
    }
  };

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/60 backdrop-blur-sm"
      role="dialog"
      aria-modal="true"
      aria-labelledby="workflow-approval-title"
    >
      <div className="bg-surface border border-border w-full max-w-2xl rounded-xl shadow-xl overflow-hidden max-h-[90vh] flex flex-col">
        {/* Header */}
        <div className="flex items-center justify-between px-6 py-4 border-b border-border flex-shrink-0">
          <div className="flex items-center gap-3">
            <AlertCircle className="w-5 h-5 text-accent-yellow" />
            <div>
              <h2 id="workflow-approval-title" className="text-lg font-bold text-text">Workflow Approval Required</h2>
              {ticketTitle && (
                <p className="text-xs text-textMuted mt-1">{ticketTitle}</p>
              )}
            </div>
          </div>
          <button
            onClick={onClose}
            disabled={isSubmitting}
            aria-label="Close modal"
            className="text-textMuted hover:text-text p-1 rounded hover:bg-surfaceHighlight transition-colors disabled:opacity-50"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Content */}
        <div className="flex-1 overflow-y-auto px-6 py-4">
          {/* Previous Step Output */}
          <div className="mb-6">
            <div className="mb-2">
              <label className="text-xs font-semibold text-textMuted uppercase tracking-wide">Previous Step Output</label>
              {previousStepName && (
                <p className="text-sm text-textMuted mt-0.5">From: {previousStepName}</p>
              )}
            </div>
            <div className="bg-background/50 border border-border rounded-lg p-4 max-h-64 overflow-y-auto text-textSec break-words">
              {approval.previousStepOutput ? (
                <div
                  className="prose prose-sm dark:prose-invert max-w-none font-sans"
                  dangerouslySetInnerHTML={{ __html: renderMarkdown(approval.previousStepOutput) }}
                />
              ) : (
                <span className="text-sm text-textMuted italic">(No output)</span>
              )}
            </div>
          </div>

          <div className="mb-6">
            <label htmlFor="workflow-approval-human-notes" className="block text-xs font-semibold text-textMuted uppercase tracking-wide mb-2">
              Human Notes <span className="normal-case font-normal">(optional)</span>
            </label>
            <textarea
              id="workflow-approval-human-notes"
              value={humanNotes}
              onChange={event => setHumanNotes(event.target.value)}
              disabled={isSubmitting}
              rows={4}
              placeholder="Add guidance for the next or previous agent..."
              className="w-full bg-background/50 border border-border rounded-lg p-3 text-sm text-text placeholder:text-textMuted resize-y focus:outline-none focus:ring-2 focus:ring-primary disabled:opacity-50"
            />
          </div>

          {/* Status Info */}
          <div className="bg-background/50 border border-border rounded-lg p-4 mb-6">
            <div className="grid grid-cols-2 gap-4">
              <div>
                <p className="text-xs text-textMuted mb-1">Status</p>
                <div className="flex items-center gap-2">
                  {approval.status === 'Pending' && (
                    <>
                      <div className="w-2 h-2 bg-accent-yellow rounded-full" />
                      <span className="text-sm text-text font-medium">{approval.status}</span>
                    </>
                  )}
                </div>
              </div>
              <div>
                <p className="text-xs text-textMuted mb-1">Created</p>
                <p className="text-sm text-text font-medium">
                  {new Date(approval.createdAt).toLocaleDateString()} {new Date(approval.createdAt).toLocaleTimeString()}
                </p>
              </div>
            </div>
          </div>

          {error && (
            <div className="bg-red-500/10 border border-red-500/30 rounded-lg p-3 mb-6 flex gap-2">
              <XCircle className="w-5 h-5 text-red-500 flex-shrink-0 mt-0.5" />
              <p className="text-sm text-red-400">{error}</p>
            </div>
          )}
        </div>

        {/* Actions */}
        <div className="flex items-center gap-2 px-6 py-4 border-t border-border bg-background/30 flex-shrink-0">
          <button
            onClick={() => handleDecision('Cancel')}
            disabled={isSubmitting}
            className="mr-auto flex items-center gap-2 px-3 py-2 border border-border rounded-lg text-sm text-red-400 hover:text-red-300 hover:bg-red-500/10 transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
          >
            {submittingDecision === 'Cancel' && <Loader2 className="w-4 h-4 animate-spin" />}
            Cancel workflow
          </button>

          <button
            onClick={() => handleDecision('Reject')}
            disabled={isSubmitting}
            className="px-4 py-2 border border-accent-red/50 text-accent-red hover:bg-accent-red/10 rounded-lg text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2"
          >
            {submittingDecision === 'Reject' ? <Loader2 className="w-4 h-4 animate-spin" /> : <XCircle className="w-4 h-4" />}
            Reject
          </button>

          <button
            onClick={() => handleDecision('Approve')}
            disabled={isSubmitting}
            className="px-4 py-2 bg-accent-emerald hover:bg-emerald-600 text-white rounded-lg text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2"
          >
            {submittingDecision === 'Approve' ? <Loader2 className="w-4 h-4 animate-spin" /> : <CheckCircle className="w-4 h-4" />}
            Approve
          </button>
        </div>
      </div>
    </div>
  );
};

export default WorkflowApprovalModal;
