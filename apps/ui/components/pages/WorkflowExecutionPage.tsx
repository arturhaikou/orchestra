import React, { useEffect, useState, useCallback, useMemo, useRef } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { ChevronLeft, Square, Loader2 } from 'lucide-react';
import { WorkflowDefinition, WorkflowExecution, WorkflowStep, WorkflowStepExecution } from '../../types';
import { getWorkflowExecution, getWorkflowDefinition } from '../../services/workflowService';
import { cancelJob } from '../../services/jobService';
import {
  onWorkflowStepStarted,
  onWorkflowStepCompleted,
  onWorkflowExecutionStatusChanged,
  onWorkflowStepJobAssigned,
} from '../../services/signalRService';
import JobStatusBadge from '../jobs/JobStatusBadge';
import { type JobStatus } from '../../types';
import WorkflowExecutionCanvas from '../workflows/execution/WorkflowExecutionCanvas';
import JobDetailPanel from '../workflows/execution/JobDetailPanel';
import { getLatestStepExecution, updateLatestStepExecutionStatus } from '../../utils/workflowStepExecution';
import useWorkflowExecutionResync from '../../hooks/useWorkflowExecutionResync';

type LoadState = 'loading' | 'ready' | 'error';

const WorkflowExecutionPage: React.FC = () => {
  const { workspaceId, executionId } = useParams<{ workspaceId: string; executionId: string }>();
  const navigate = useNavigate();

  const [loadState, setLoadState] = useState<LoadState>('loading');
  const [execution, setExecution] = useState<WorkflowExecution | null>(null);
  const [definition, setDefinition] = useState<WorkflowDefinition | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const executionRefreshRequestId = useRef(0);

  // Side panel state
  const [selectedStepId, setSelectedStepId] = useState<string | null>(null);
  const [selectedJobId, setSelectedJobId] = useState<string | undefined>(undefined);
  const selectedStep = useMemo(
    () => definition?.steps.find(step => step.id === selectedStepId) ?? null,
    [definition, selectedStepId],
  );

  const selectedStepExecution = useMemo<WorkflowStepExecution | undefined>(() => {
    if (!selectedStep || !execution || !definition) return undefined;
    const isInDefinition = definition.steps.some(s => s.id === selectedStep.id);
    if (!isInDefinition) return undefined;
    return getLatestStepExecution(execution.stepExecutions, selectedStep.order);
  }, [selectedStep, execution, definition]);

  useEffect(() => {
    if (!selectedStepId) {
      setSelectedJobId(undefined);
      return;
    }
    const latestJobId = selectedStepExecution?.jobId;
    if (latestJobId) setSelectedJobId(latestJobId);
  }, [selectedStepId, selectedStepExecution?.jobId]);

  const loadInitialData = useCallback(async () => {
    if (!executionId) return;
    const requestId = ++executionRefreshRequestId.current;
    try {
      const exec = await getWorkflowExecution(executionId);
      const def  = await getWorkflowDefinition(exec.workflowDefinitionId);
      if (requestId !== executionRefreshRequestId.current) return;
      setExecution(exec);
      setDefinition(def);
      setLoadState('ready');
    } catch {
      if (requestId === executionRefreshRequestId.current) setLoadState('error');
    }
  }, [executionId]);

  const refreshExecution = useCallback(async () => {
    if (!executionId) return;
    const requestId = ++executionRefreshRequestId.current;
    try {
      const exec = await getWorkflowExecution(executionId);
      if (requestId === executionRefreshRequestId.current) setExecution(exec);
    } catch (error) {
      console.error(error);
    }
  }, [executionId]);

  const resyncExecution = useWorkflowExecutionResync({
    status: execution?.status,
    enabled: loadState === 'ready',
    refresh: refreshExecution,
    refreshOnConnectionReady: refreshExecution,
  });

  useEffect(() => {
    void loadInitialData();
    return () => { executionRefreshRequestId.current += 1; };
  }, [loadInitialData]);

  // Real-time updates
  useEffect(() => {
    if (!executionId || loadState !== 'ready') return;

    const offStarted = onWorkflowStepStarted(ev => {
      if (ev.workflowExecutionId !== executionId) return;
      executionRefreshRequestId.current += 1;
      setExecution(prev => {
        if (!prev || prev.status === 'Cancelled') return prev;
        const matches = prev.stepExecutions.filter(se => se.stepIndex === ev.stepIndex);
        const latest = matches[matches.length - 1];
        // Only merge into the latest entry if it's still in-flight — a
        // latest entry that already finished means this is a fresh
        // loopback re-execution of the same step, so append a new entry
        // rather than resurrecting the old one.
        if (latest && latest.status !== 'Completed' && latest.status !== 'Failed') {
          return {
            ...prev,
            status: 'Running',
            currentStepIndex: ev.stepIndex,
            stepExecutions: prev.stepExecutions.map(se => se === latest ? { ...se, status: 'Running' } : se),
          };
        }
        return {
          ...prev,
          status: 'Running',
          currentStepIndex: ev.stepIndex,
          stepExecutions: [
            ...prev.stepExecutions,
            {
              id: `temp-${ev.stepIndex}-${prev.stepExecutions.length}`,
              workflowExecutionId: executionId,
              stepIndex: ev.stepIndex,
              status: 'Running',
              startedAt: new Date().toISOString(),
            },
          ],
        };
      });
    });

    const offCompleted = onWorkflowStepCompleted(ev => {
      if (ev.workflowExecutionId !== executionId) return;
      setExecution(prev => {
        if (!prev || prev.status === 'Cancelled') return prev;
        return {
          ...prev,
          stepExecutions: updateLatestStepExecutionStatus(
            prev.stepExecutions,
            ev.stepIndex,
            ev.status as WorkflowStepExecution['status'],
          ),
        };
      });
      resyncExecution();
    });

    const offStatus = onWorkflowExecutionStatusChanged(ev => {
      if (ev.workflowExecutionId !== executionId) return;
      setExecution(prev => {
        if (!prev || prev.status === 'Cancelled') return prev;
        const status = ev.status as WorkflowExecution['status'];
        return {
          ...prev,
          status,
          stepExecutions: status === 'WaitingForInput'
            ? updateLatestStepExecutionStatus(prev.stepExecutions, prev.currentStepIndex, 'WaitingForInput')
            : status === 'Running'
              ? updateLatestStepExecutionStatus(prev.stepExecutions, prev.currentStepIndex, 'Running')
            : prev.stepExecutions,
        };
      });
      if (ev.status !== 'Running') resyncExecution();
    });

    const offJobAssigned = onWorkflowStepJobAssigned(ev => {
      if (ev.workflowExecutionId !== executionId) return;
      executionRefreshRequestId.current += 1;
      setExecution(prev => {
        if (!prev) return prev;
        const matches = prev.stepExecutions.filter(se => se.stepIndex === ev.stepIndex);
        const latest = matches[matches.length - 1];
        if (!latest) return prev;
        return {
          ...prev,
          status: 'Running',
          currentStepIndex: ev.stepIndex,
          stepExecutions: prev.stepExecutions.map(se => se === latest
            ? { ...se, jobId: ev.jobId, status: 'Running' }
            : se),
        };
      });
    });

    return () => { offStarted(); offCompleted(); offStatus(); offJobAssigned(); };
  }, [executionId, loadState, resyncExecution]);

  const handleStop = async () => {
    if (!execution?.workflowJobId) return;
    setCancelling(true);
    try {
      await cancelJob(execution.workflowJobId);
    } catch {
      // ignore
    } finally {
      setCancelling(false);
    }
  };

  const handleNodeClick = useCallback((stepId: string, _step: WorkflowStep, jobId?: string) => {
    setSelectedStepId(prev => prev === stepId ? null : stepId);
    setSelectedJobId(prev => prev === undefined || stepId !== selectedStepId ? jobId : undefined);
  }, [selectedStepId]);

  const isStoppable = execution?.status === 'Running' || execution?.status === 'WaitingForInput';

  if (loadState === 'loading') {
    return (
      <div className="flex-1 flex items-center justify-center">
        <Loader2 className="w-8 h-8 animate-spin text-primary" />
      </div>
    );
  }

  if (loadState === 'error' || !execution || !definition) {
    return (
      <div className="flex-1 flex items-center justify-center text-red-400">
        Failed to load workflow execution.
      </div>
    );
  }

  return (
    <div className="flex flex-col h-full">
      {/* Header */}
      <div className="flex items-center justify-between px-5 py-3 border-b border-border shrink-0 bg-surface">
        <div className="flex items-center gap-3 min-w-0">
          <button
            onClick={() => navigate(`/workspaces/${workspaceId}/jobs`)}
            className="flex items-center gap-1 text-textMuted hover:text-text text-sm transition-colors shrink-0"
          >
            <ChevronLeft className="w-4 h-4" />
            Jobs
          </button>
          <span className="text-textMuted text-sm">|</span>
          <span className="text-sm font-semibold text-text truncate">{definition.name}</span>
        </div>

        <div className="flex items-center gap-3 shrink-0 ml-3">
          <JobStatusBadge status={execution.status as JobStatus} />
          {isStoppable && (
            <button
              onClick={handleStop}
              disabled={cancelling}
              className="flex items-center gap-1.5 text-red-400 hover:text-red-300 text-sm font-medium disabled:opacity-50"
            >
              <Square className="w-3.5 h-3.5" />
              {cancelling ? 'Stopping…' : 'Stop'}
            </button>
          )}
        </div>
      </div>

      {/* Canvas + side panel */}
      <div className="flex flex-1 overflow-hidden">
        <div className="flex-1 min-w-0 overflow-hidden">
          <WorkflowExecutionCanvas
            definition={definition}
            execution={execution}
            onNodeClick={handleNodeClick}
          />
        </div>

        {selectedStep && (
          <JobDetailPanel
            step={selectedStep}
            jobId={selectedJobId}
            stepExecutionStatus={
              execution.status === 'Cancelled' &&
              selectedStepExecution?.status !== 'Completed' &&
              selectedStepExecution?.status !== 'Failed' &&
              selectedStepExecution?.status !== 'Cancelled'
                ? 'Cancelled'
                : selectedStepExecution?.status
            }
            onClose={() => {
              setSelectedStepId(null);
              setSelectedJobId(undefined);
            }}
          />
        )}
      </div>
    </div>
  );
};

export default WorkflowExecutionPage;
