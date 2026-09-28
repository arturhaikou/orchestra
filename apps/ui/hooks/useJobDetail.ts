import { useState, useEffect, useCallback, useRef } from 'react';
import { JobDetail, JobStep, JobStepType } from '../types';
import { getJobDetail } from '../services/jobService';
import { onConnectionReady, onJobStepAdded, onJobStatusChanged } from '../services/signalRService';

export const useJobDetail = (jobId: string) => {
  const [job, setJob] = useState<JobDetail | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const fetchRequestId = useRef(0);
  const initialLoadPending = useRef(true);
  const refreshAfterInitialLoad = useRef(false);
  const loadedJobId = useRef<string | null>(null);
  const knownStepIds = useRef(new Set<string>());

  const refetch = useCallback(async () => {
    if (!jobId) return;
    if (initialLoadPending.current) {
      refreshAfterInitialLoad.current = true;
      return;
    }

    const requestId = ++fetchRequestId.current;
    try {
      const data = await getJobDetail(jobId);
      if (requestId === fetchRequestId.current) {
        knownStepIds.current = new Set(data.steps.map(step => step.id));
        setJob(data);
        setError(null);
      }
    } catch (err) {
      console.error('Failed to refetch job detail:', err);
      if (requestId === fetchRequestId.current) setError('Failed to refetch job detail');
    }
  }, [jobId]);

  useEffect(() => {
    const requestId = ++fetchRequestId.current;
    if (loadedJobId.current !== jobId) {
      loadedJobId.current = jobId;
      knownStepIds.current.clear();
    }
    initialLoadPending.current = true;
    refreshAfterInitialLoad.current = false;
    setIsLoading(true);
    setError(null);
    setJob(null);

    const fetch = async () => {
      try {
        const data = await getJobDetail(jobId);
        if (requestId === fetchRequestId.current) {
          knownStepIds.current = new Set(data.steps.map(step => step.id));
          setJob(data);
        }
      } catch {
        if (requestId === fetchRequestId.current) setError('Failed to load job detail');
      } finally {
        if (requestId === fetchRequestId.current) {
          initialLoadPending.current = false;
          setIsLoading(false);
          if (refreshAfterInitialLoad.current) {
            refreshAfterInitialLoad.current = false;
            void refetch();
          }
        }
      }
    };
    void fetch();
    return () => {
      fetchRequestId.current += 1;
    };
  }, [jobId, refetch]);

  useEffect(() => {
    if (!jobId) return;

    const offStepAdded = onJobStepAdded((event: any) => {
      if (event.jobId !== jobId) return;
      if (initialLoadPending.current) {
        refreshAfterInitialLoad.current = true;
        return;
      }
      if (knownStepIds.current.has(event.stepId)) return;
      knownStepIds.current.add(event.stepId);
      fetchRequestId.current += 1;

      const newStep: JobStep = {
        id: event.stepId,
        stepType: event.stepType as JobStepType,
        sequence: event.sequence,
        timestamp: event.timestamp,
        content: event.content,
        toolName: event.toolName,
        isJson: event.isJson,
        durationMs: event.durationMs,
        isError: event.isError,
        parentStepId: event.parentStepId ?? undefined,
        agentId: event.agentId ?? undefined,
        agentName: event.agentName ?? undefined,
      };
      setJob(prev => {
        if (!prev || prev.steps.some(step => step.id === event.stepId)) return prev;
        const steps = [...prev.steps, newStep].sort((a, b) => a.sequence - b.sequence);
        return { ...prev, steps };
      });
    });

    const offStatusChanged = onJobStatusChanged((event: { jobId: string }) => {
      if (event.jobId !== jobId) return;
      if (initialLoadPending.current) {
        refreshAfterInitialLoad.current = true;
        return;
      }
      void refetch();
    });

    const unsubscribeConnectionReady = onConnectionReady(refetch);

    return () => {
      offStepAdded();
      offStatusChanged();
      unsubscribeConnectionReady();
    };
  }, [jobId, refetch]);

  return { job, isLoading, error, setJob, refetch };
};
