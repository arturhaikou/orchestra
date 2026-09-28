import React, { useCallback, useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { GitBranch, ChevronDown, ChevronRight, Square } from 'lucide-react';
import { JobStatus, JobSummary, WorkflowDefinition, WorkflowExecution } from '../../types';
import JobStatusBadge from './JobStatusBadge';
import { cancelJob } from '../../services/jobService';
import { getWorkflowDefinition, getWorkflowExecution } from '../../services/workflowService';
import {
  onConnectionReady,
  onWorkflowExecutionStatusChanged,
  onWorkflowStepCompleted,
  onWorkflowStepJobAssigned,
  onWorkflowStepStarted,
} from '../../services/signalRService';
import { getLatestStepExecution } from '../../utils/workflowStepExecution';

interface Props {
  job: JobSummary;
  stepJobs: JobSummary[];
  workspaceId: string;
  onCancelled?: () => void;
}

const WorkflowJobCard: React.FC<Props> = ({ job, stepJobs, workspaceId, onCancelled }) => {
  const navigate = useNavigate();
  const [expanded, setExpanded] = useState(true);
  const [cancelling, setCancelling] = useState(false);
  const [workflowExecution, setWorkflowExecution] = useState<WorkflowExecution | null>(null);
  const [workflowDefinition, setWorkflowDefinition] = useState<WorkflowDefinition | null>(null);
  const [isWorkflowLoading, setIsWorkflowLoading] = useState(true);
  const [workflowLoadError, setWorkflowLoadError] = useState(false);
  const workflowExecutionId = job.workflowExecutionId;
  const workflowRequestId = useRef(0);

  const loadWorkflowData = useCallback(async () => {
    const requestId = ++workflowRequestId.current;
    if (!workflowExecutionId) {
      setIsWorkflowLoading(false);
      return;
    }

    setIsWorkflowLoading(true);
    try {
      const execution = await getWorkflowExecution(workflowExecutionId);
      const definition = await getWorkflowDefinition(execution.workflowDefinitionId);
      if (requestId !== workflowRequestId.current) return;
      setWorkflowExecution(execution);
      setWorkflowDefinition(definition);
      setWorkflowLoadError(false);
    } catch {
      if (requestId === workflowRequestId.current) setWorkflowLoadError(true);
    } finally {
      if (requestId === workflowRequestId.current) setIsWorkflowLoading(false);
    }
  }, [workflowExecutionId]);

  useEffect(() => {
    void loadWorkflowData();
  }, [loadWorkflowData]);

  useEffect(() => {
    if (!workflowExecutionId) return;

    const refreshForExecution = (event: { workflowExecutionId: string }) => {
      if (event.workflowExecutionId === workflowExecutionId) void loadWorkflowData();
    };
    const offStarted = onWorkflowStepStarted(refreshForExecution);
    const offCompleted = onWorkflowStepCompleted(refreshForExecution);
    const offStatusChanged = onWorkflowExecutionStatusChanged(refreshForExecution);
    const offJobAssigned = onWorkflowStepJobAssigned(refreshForExecution);
    const offConnectionReady = onConnectionReady(() => void loadWorkflowData());

    return () => {
      offStarted();
      offCompleted();
      offStatusChanged();
      offJobAssigned();
      offConnectionReady();
    };
  }, [loadWorkflowData, workflowExecutionId]);

  const isStoppable = job.status === 'Running' || job.status === 'WaitingForInput';

  const handleStop = async (e: React.MouseEvent) => {
    e.stopPropagation();
    setCancelling(true);
    try {
      await cancelJob(job.id);
      onCancelled?.();
    } catch {
      setCancelling(false);
    }
  };

  const duration = job.completedAt && job.startedAt
    ? Math.round((new Date(job.completedAt).getTime() - new Date(job.startedAt).getTime()) / 1000)
    : null;

  const sortedSteps = [...stepJobs].sort(
    (a, b) => new Date(a.createdAt).getTime() - new Date(b.createdAt).getTime()
  );
  const workflowSteps = workflowDefinition?.steps.slice().sort((a, b) => a.order - b.order);

  return (
    <div
      className="bg-surface border border-border border-l-4 border-l-indigo-500/60 rounded-xl p-4 flex flex-col gap-3 cursor-pointer hover:border-indigo-400/50 transition-colors"
      onClick={() => job.workflowExecutionId && navigate(`/workspaces/${workspaceId}/workflow-executions/${job.workflowExecutionId}`)}
    >
      <div
        className="flex justify-between items-start"
        onClick={e => { e.stopPropagation(); setExpanded(ex => !ex); }}
      >
        <div className="flex items-center gap-2 min-w-0">
          <GitBranch className="w-4 h-4 text-indigo-400 shrink-0" />
          <div className="min-w-0">
            <p className="text-text font-semibold text-sm">{job.agentName}</p>
            {job.ticketTitle && (
              <p className="text-textMuted text-xs mt-0.5 truncate max-w-[200px]">{job.ticketTitle}</p>
            )}
          </div>
        </div>
        <div className="flex items-center gap-2 shrink-0 ml-2">
          {isStoppable && (
            <button
              onClick={handleStop}
              disabled={cancelling}
              className="flex items-center gap-1 text-red-400 hover:text-red-300 text-xs font-medium disabled:opacity-50"
            >
              <Square className="w-3 h-3" />
              {cancelling ? 'Stopping…' : 'Stop'}
            </button>
          )}
          <JobStatusBadge status={job.status} />
          {expanded
            ? <ChevronDown className="w-4 h-4 text-textMuted" />
            : <ChevronRight className="w-4 h-4 text-textMuted" />}
        </div>
      </div>

      {expanded && workflowSteps && workflowExecution && workflowExecutionId && (
        <div className="border-t border-border pt-2 space-y-1">
          {workflowSteps.map(step => {
            const stepExecution = getLatestStepExecution(workflowExecution.stepExecutions, step.order);
            const stepJob = stepExecution?.jobId
              ? stepJobs.find(candidate => candidate.id === stepExecution.jobId)
              : undefined;
            const activeStepStatus = stepExecution?.status === 'Running' || stepExecution?.status === 'WaitingForInput'
              ? stepExecution.status
              : undefined;
            const hasTerminalStepStatus = stepExecution?.status === 'Completed' ||
              stepExecution?.status === 'Failed' ||
              stepExecution?.status === 'Cancelled';
            const status: JobStatus = hasTerminalStepStatus
              ? stepExecution.status
              : workflowExecution?.status === 'Cancelled'
                ? 'Cancelled'
                : activeStepStatus ?? stepJob?.status ?? stepExecution?.status ?? 'Pending';
            const label = step.stepType === 'HumanApproval'
              ? 'Human approval'
              : step.stepType === 'Condition'
                ? 'Condition'
                : step.agentName || 'Agent step';
            const jobId = stepExecution?.jobId;
            const statusLabel = status === 'WaitingForInput' ? 'Waiting Input' : status;

            return (
              <button
                key={step.id}
                type="button"
                aria-label={`${label}: ${statusLabel}`}
                className="w-full flex items-center gap-2 px-2 py-1.5 rounded-lg hover:bg-surfaceHighlight cursor-pointer transition-colors text-left"
                onClick={e => {
                  e.stopPropagation();
                  navigate(jobId
                    ? `/workspaces/${workspaceId}/jobs/${jobId}`
                    : `/workspaces/${workspaceId}/workflow-executions/${workflowExecutionId}`);
                }}
              >
                <span className="text-[11px] text-textMuted w-4 shrink-0 text-center font-mono">{step.order + 1}</span>
                <span className="text-xs text-text flex-1 truncate">{label}</span>
                <JobStatusBadge status={status} />
              </button>
            );
          })}
        </div>
      )}

      {expanded && !workflowSteps && sortedSteps.length > 0 && (
        <div className="border-t border-border pt-2 space-y-1">
          {sortedSteps.map((step, idx) => (
            <div
              key={step.id}
              className="flex items-center gap-2 px-2 py-1.5 rounded-lg hover:bg-surfaceHighlight cursor-pointer transition-colors"
              onClick={e => { e.stopPropagation(); navigate(`/workspaces/${workspaceId}/jobs/${step.id}`); }}
            >
              <span className="text-[11px] text-textMuted w-4 shrink-0 text-center font-mono">{idx + 1}</span>
              <span className="text-xs text-text flex-1 truncate">{step.agentName}</span>
              <JobStatusBadge status={step.status} />
            </div>
          ))}
        </div>
      )}

      {expanded && workflowLoadError && (
        <p className="text-xs text-red-400 border-t border-border pt-2">Workflow steps could not be loaded.</p>
      )}

      {expanded && isWorkflowLoading && (
        <p className="text-xs text-textMuted border-t border-border pt-2">Loading workflow steps...</p>
      )}

      {expanded && !isWorkflowLoading && !workflowLoadError && !workflowSteps && sortedSteps.length === 0 && (
        <p className="text-xs text-textMuted border-t border-border pt-2">No steps started yet.</p>
      )}

      <div className="flex items-center gap-3 text-xs text-textMuted border-t border-border pt-2 mt-auto">
        <span className="flex items-center gap-1">
          <GitBranch className="w-3 h-3" />
          Workflow
        </span>
        {duration !== null && <span>{duration}s</span>}
        {sortedSteps.length > 0 && (
          <span>{sortedSteps.length} step{sortedSteps.length !== 1 ? 's' : ''}</span>
        )}
        <span className="ml-auto">{new Date(job.createdAt).toLocaleString()}</span>
      </div>
    </div>
  );
};

export default WorkflowJobCard;
