import React, { useEffect, useState, useMemo, useCallback, useRef } from 'react';
import {
  X, Play, CheckCircle, CheckCircle2, XCircle, Wrench, MessageSquare, Zap,
  ChevronRight, ChevronDown, GitBranch, Clock,
} from 'lucide-react';
import { marked } from 'marked';
import { JobDetail, JobStep, JobStepType, WorkflowExecutionStatus, WorkflowStep } from '../../../types';
import { getJobDetail } from '../../../services/jobService';
import { onConnectionReady, onJobStepAdded, onJobStatusChanged } from '../../../services/signalRService';
import { buildExecutionTree } from '../../../utils/executionTree';
import JobStatusBadge from '../../jobs/JobStatusBadge';
import SubAgentCallNode from '../../jobs/SubAgentCallNode';

// ── Step rendering (mirrored from JobDetailPage) ──────────────────────────────

const numericStepTypeMap: Record<number, JobStepType> = {
  0: 'AgentStarted', 1: 'ThinkingMessage', 2: 'ToolCallStarted', 3: 'ToolCallCompleted',
  4: 'AgentCompleted', 5: 'AgentFailed', 6: 'SubAgentCallStarted', 7: 'SubAgentCallCompleted',
  8: 'ConditionInputContext', 9: 'ConditionEvaluated',
};

const stepIcon: Record<JobStepType, React.ReactNode> = {
  AgentStarted:          <Play className="w-4 h-4 text-emerald-400" />,
  ThinkingMessage:       <MessageSquare className="w-4 h-4 text-blue-400" />,
  ToolCallStarted:       <Wrench className="w-4 h-4 text-yellow-400" />,
  ToolCallCompleted:     <CheckCircle className="w-4 h-4 text-emerald-400" />,
  AgentCompleted:        <Zap className="w-4 h-4 text-emerald-400" />,
  AgentFailed:           <XCircle className="w-4 h-4 text-red-400" />,
  SubAgentCallStarted:   null,
  SubAgentCallCompleted: null,
  ConditionInputContext: <GitBranch className="w-4 h-4 text-amber-400" />,
  ConditionEvaluated:    <CheckCircle className="w-4 h-4 text-amber-400" />,
};

function getStepLabel(step: JobStep): string {
  const t: JobStepType = typeof step.stepType === 'number'
    ? numericStepTypeMap[step.stepType] ?? 'AgentStarted'
    : step.stepType;
  switch (t) {
    case 'AgentStarted':          return 'Agent started';
    case 'ThinkingMessage':       return 'Thinking…';
    case 'ToolCallStarted':       return step.toolName ? `Call: ${step.toolName}` : 'Tool call';
    case 'ToolCallCompleted':     return step.toolName ? `Result: ${step.toolName}` : 'Tool result';
    case 'AgentCompleted':        return 'Agent completed';
    case 'AgentFailed':           return 'Agent failed';
    case 'SubAgentCallStarted':   return step.agentName ?? step.toolName ?? 'Sub-agent';
    case 'SubAgentCallCompleted': return `${step.agentName ?? step.toolName ?? 'Sub-agent'} done`;
    case 'ConditionInputContext': return 'Condition context';
    case 'ConditionEvaluated':    return 'Condition evaluated';
    default:                      return 'Step';
  }
}

interface JobStepAddedEvent {
  jobId: string;
  stepId: string;
  stepType: JobStepType | number;
  sequence: number;
  timestamp: string;
  content?: string | null;
  toolName?: string | null;
  isJson: boolean;
  durationMs?: number | null;
  isError: boolean;
  parentStepId?: string | null;
  agentId?: string | null;
  agentName?: string | null;
}

function normalizeJobStepType(stepType: JobStepType | number): JobStepType {
  return typeof stepType === 'number'
    ? numericStepTypeMap[stepType] ?? 'AgentStarted'
    : stepType;
}

function unwrapJson(raw: string): string {
  const t = raw.trim();
  if (t.startsWith('"') && t.endsWith('"')) {
    try { return JSON.parse(t) as string; } catch { /* not JSON string */ }
  }
  return raw;
}

const PROSE = 'prose prose-sm max-w-none prose-headings:text-indigo-400 prose-headings:font-semibold prose-p:text-text prose-li:text-text prose-strong:text-text prose-a:text-indigo-400 prose-code:text-emerald-400 prose-pre:bg-black';

const MarkdownContent: React.FC<{ content: string }> = ({ content }) => {
  const html = useMemo(() => marked.parse(unwrapJson(content), { async: false }) as string, [content]);
  return <div className={PROSE} dangerouslySetInnerHTML={{ __html: html }} />;
};

const StepRow: React.FC<{ step: JobStep }> = ({ step }) => {
  const [expanded, setExpanded] = useState(false);
  const normalizedType: JobStepType = typeof step.stepType === 'number'
    ? numericStepTypeMap[step.stepType] ?? 'AgentStarted'
    : step.stepType;
  const isExpandable = !!step.content;
  const fmtJson = useMemo(() => {
    if (!step.isJson || !step.content) return step.content ?? '';
    try { return JSON.stringify(JSON.parse(step.content), null, 2); } catch { return step.content; }
  }, [step.content, step.isJson]);

  return (
    <div className={`border-l-2 pl-4 py-2 ${step.isError ? 'border-red-500' : 'border-border'}`}>
      <div
        className={`flex items-center gap-2 ${isExpandable ? 'cursor-pointer' : ''}`}
        onClick={() => isExpandable && setExpanded(e => !e)}
      >
        {stepIcon[normalizedType]}
        <span className="text-text text-sm font-medium flex-1">{getStepLabel(step)}</span>
        {step.durationMs != null && <span className="text-xs text-textMuted">{step.durationMs}ms</span>}
        <span className="text-xs text-textMuted">{new Date(step.timestamp).toLocaleTimeString()}</span>
        {isExpandable && (expanded ? <ChevronDown className="w-3 h-3 text-textMuted shrink-0" /> : <ChevronRight className="w-3 h-3 text-textMuted shrink-0" />)}
      </div>
      {expanded && step.content && (
        <div className="mt-2">
          {step.isJson
            ? <pre className="bg-black text-emerald-400 rounded p-3 text-xs font-mono overflow-x-auto whitespace-pre-wrap">{fmtJson}</pre>
            : <MarkdownContent content={step.content} />}
        </div>
      )}
    </div>
  );
};

// ── Panel ─────────────────────────────────────────────────────────────────────

interface JobDetailPanelProps {
  step: WorkflowStep;
  jobId?: string;
  stepExecutionStatus?: WorkflowExecutionStatus;
  onClose: () => void;
}

const JobDetailPanel: React.FC<JobDetailPanelProps> = ({
  step,
  jobId,
  stepExecutionStatus,
  onClose,
}) => {
  const [job, setJob] = useState<JobDetail | null>(null);
  const [isLoading, setIsLoading] = useState(false);
  const fetchRequestId = useRef(0);
  const loadedJobId = useRef<string | null>(null);
  const receivedStepIds = useRef(new Set<string>());
  const initialLoadPending = useRef(false);
  const refreshAfterInitialLoad = useRef(false);
  const hasLoadedJob = useRef(false);

  const fetchJob = useCallback(async (id: string) => {
    if (loadedJobId.current !== id) {
      loadedJobId.current = id;
      receivedStepIds.current.clear();
      initialLoadPending.current = true;
      refreshAfterInitialLoad.current = false;
      hasLoadedJob.current = false;
    }
    const requestId = ++fetchRequestId.current;
    setIsLoading(true);
    try {
      const data = await getJobDetail(id);
      if (requestId === fetchRequestId.current) {
        receivedStepIds.current = new Set(data.steps.map(step => step.id));
        hasLoadedJob.current = true;
        setJob(data);
      }
    } catch (error) {
      console.error('Failed to refresh job detail:', error);
    } finally {
      if (requestId === fetchRequestId.current) {
        setIsLoading(false);
        if (initialLoadPending.current) {
          initialLoadPending.current = false;
          if (refreshAfterInitialLoad.current) {
            refreshAfterInitialLoad.current = false;
            void fetchJob(id);
          }
        }
      }
    }
  }, []);

  useEffect(() => {
    if (!jobId) {
      fetchRequestId.current += 1;
      loadedJobId.current = null;
      receivedStepIds.current.clear();
      initialLoadPending.current = false;
      refreshAfterInitialLoad.current = false;
      hasLoadedJob.current = false;
      setJob(null);
      return;
    }
    fetchJob(jobId);
  }, [jobId, fetchJob]);

  useEffect(() => {
    if (!jobId) return;

    const offStep = onJobStepAdded((data: JobStepAddedEvent) => {
      if (data.jobId !== jobId) return;
      const stepType = normalizeJobStepType(data.stepType);
      if (initialLoadPending.current) {
        refreshAfterInitialLoad.current = true;
        return;
      }
      if (!hasLoadedJob.current) {
        void fetchJob(jobId);
        return;
      }
      if (receivedStepIds.current.has(data.stepId)) return;
      receivedStepIds.current.add(data.stepId);
      fetchRequestId.current += 1;
      const newStep: JobStep = {
        id: data.stepId,
        stepType,
        sequence: data.sequence,
        timestamp: data.timestamp,
        content: data.content ?? undefined,
        toolName: data.toolName ?? undefined,
        isJson: data.isJson,
        durationMs: data.durationMs ?? undefined,
        isError: data.isError,
        parentStepId: data.parentStepId ?? undefined,
        agentId: data.agentId ?? undefined,
        agentName: data.agentName ?? undefined,
      };
      setJob(prev => {
        if (!prev || prev.steps.some(step => step.id === data.stepId)) return prev;
        const steps = [...prev.steps, newStep].sort((a, b) => a.sequence - b.sequence);
        return { ...prev, steps };
      });
    });

    const offStatus = onJobStatusChanged((data: any) => {
      if (data.jobId !== jobId) return;
      void fetchJob(jobId);
    });
    const offConnectionReady = onConnectionReady(() => void fetchJob(jobId));

    return () => { offStep(); offStatus(); offConnectionReady(); };
  }, [jobId, fetchJob]);

  const isCondition = step.stepType === 'Condition';
  const isHumanApproval = step.stepType === 'HumanApproval';
  const showInitialLoading = isLoading && !job;
  const duration = job?.startedAt && job?.completedAt
    ? Math.round((new Date(job.completedAt).getTime() - new Date(job.startedAt).getTime()) / 1000)
    : null;

  return (
    <div className="flex flex-col h-full w-[380px] min-w-[320px] max-w-[420px] bg-surface border-l border-border">
      {/* Header */}
      <div className="flex items-center justify-between px-4 py-3 border-b border-border shrink-0">
        <div className="flex items-center gap-2 min-w-0">
          {isHumanApproval
            ? <CheckCircle2 className="w-4 h-4 text-purple-400 shrink-0" />
            : <GitBranch className="w-4 h-4 text-indigo-400 shrink-0" />}
          <span className="text-sm font-semibold text-text truncate">
            {isCondition ? 'Condition' : isHumanApproval ? 'Human approval' : (step.agentName || 'Agent step')}
          </span>
        </div>
        <div className="flex items-center gap-2 ml-2 shrink-0">
          {job && <JobStatusBadge status={job.status} />}
          {isHumanApproval && stepExecutionStatus && <JobStatusBadge status={stepExecutionStatus} />}
          <button
            onClick={onClose}
            className="p-1 rounded text-textMuted hover:text-text hover:bg-surfaceHighlight transition-colors"
          >
            <X className="w-4 h-4" />
          </button>
        </div>
      </div>

      {/* Body */}
      <div className="flex-1 overflow-y-auto px-4 py-4 space-y-4">
        {/* Condition expression header */}
        {isCondition && (
          <div>
            <p className="text-xs font-semibold text-textMuted uppercase tracking-wider mb-1">Condition</p>
            <p className="text-sm text-text bg-black/20 rounded-lg p-3 italic">
              {step.condition || 'No condition set'}
            </p>
          </div>
        )}

        {/* Meta */}
        {(duration !== null || job) && (
          <div className="flex items-center gap-4 text-xs text-textMuted">
            {duration !== null && (
              <span className="flex items-center gap-1">
                <Clock className="w-3 h-3" /> {duration}s
              </span>
            )}
          </div>
        )}

        {/* Steps timeline */}
        {showInitialLoading && (
          <p className="text-sm text-textMuted text-center py-4">Loading…</p>
        )}

        {isLoading && job && (
          <p className="text-xs text-textMuted text-center py-1">Refreshing execution…</p>
        )}

        {!showInitialLoading && isHumanApproval && (
          <div className={`rounded-lg p-4 text-sm ${
            stepExecutionStatus === 'WaitingForInput'
              ? 'bg-yellow-500/10 border border-yellow-500/20 text-yellow-300'
              : stepExecutionStatus === 'Failed'
                ? 'bg-red-500/10 border border-red-500/20 text-red-300'
                : stepExecutionStatus === 'Completed'
                  ? 'bg-emerald-500/10 border border-emerald-500/20 text-emerald-300'
                  : 'bg-background/50 border border-border text-textMuted'
          }`}>
            {stepExecutionStatus === 'WaitingForInput'
              ? 'Awaiting user approval.'
              : stepExecutionStatus === 'Completed'
                ? 'Approval step completed.'
                : stepExecutionStatus === 'Failed'
                  ? 'Approval step failed.'
                  : stepExecutionStatus === 'Cancelled'
                    ? 'Approval step cancelled.'
                    : 'Approval has not been requested yet.'}
          </div>
        )}

        {!showInitialLoading && !jobId && !isHumanApproval && (
          <p className="text-sm text-textMuted text-center py-4">
            {isCondition ? 'Condition has not been evaluated yet.' : 'Not started yet.'}
          </p>
        )}

        {!showInitialLoading && jobId && job && job.steps.length === 0 && (
          <p className="text-sm text-textMuted text-center py-4">No steps recorded yet.</p>
        )}

        {!showInitialLoading && job && job.steps.length > 0 && (
          <div className="space-y-1">
            <p className="text-xs font-semibold text-textMuted uppercase tracking-wider mb-2">Execution Timeline</p>
            {buildExecutionTree(job.steps).map(node => {
              const t: JobStepType = typeof node.step.stepType === 'number'
                ? numericStepTypeMap[node.step.stepType] ?? 'AgentStarted'
                : node.step.stepType;
              if (t === 'SubAgentCallStarted') {
                return (
                  <SubAgentCallNode
                    key={node.step.id}
                    node={node}
                    renderStepRow={s => <StepRow key={s.id} step={s} />}
                  />
                );
              }
              return <StepRow key={node.step.id} step={node.step} />;
            })}
          </div>
        )}

        {!showInitialLoading && !isCondition && job?.finalResponse && (
          <div className="bg-black/20 rounded-xl p-3">
            <p className="text-xs font-semibold text-textMuted uppercase tracking-wider mb-2">Final Response</p>
            <MarkdownContent content={job.finalResponse} />
          </div>
        )}

        {!showInitialLoading && job?.errorMessage && (
          <div className="bg-red-500/10 border border-red-500/20 rounded-xl p-3">
            <p className="text-xs font-semibold text-red-400 uppercase tracking-wider mb-2">Error</p>
            <p className="text-red-400 text-sm font-mono">{job.errorMessage}</p>
          </div>
        )}
      </div>
    </div>
  );
};

export default JobDetailPanel;
