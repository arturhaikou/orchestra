import { useCallback, useEffect, useRef } from 'react';
import { WorkflowExecutionStatus } from '../types';
import { onConnectionReady } from '../services/signalRService';

const RESYNC_INTERVAL_MS = 15_000;

type RefreshWorkflowExecution = () => void | Promise<void>;

interface UseWorkflowExecutionResyncOptions {
  status: WorkflowExecutionStatus | null | undefined;
  enabled: boolean;
  refresh: RefreshWorkflowExecution;
  refreshOnConnectionReady?: RefreshWorkflowExecution;
}

const isExecutionActive = (status: WorkflowExecutionStatus | null | undefined): boolean =>
  status === 'Pending' || status === 'Running' || status === 'WaitingForInput';

const useWorkflowExecutionResync = ({
  status,
  enabled,
  refresh,
  refreshOnConnectionReady,
}: UseWorkflowExecutionResyncOptions): (() => void) => {
  const refreshRef = useRef(refresh);
  const reconnectRefreshRef = useRef(refreshOnConnectionReady ?? refresh);
  const enabledRef = useRef(enabled);
  const refreshInFlightRef = useRef(false);
  const queuedRefreshRef = useRef<RefreshWorkflowExecution | null>(null);

  refreshRef.current = refresh;
  reconnectRefreshRef.current = refreshOnConnectionReady ?? refresh;
  enabledRef.current = enabled;

  const runRefresh = useCallback((refreshCallback?: RefreshWorkflowExecution) => {
    if (!enabledRef.current || document.visibilityState === 'hidden') return;

    const requestRefresh = refreshCallback ?? refreshRef.current;
    if (refreshInFlightRef.current) {
      queuedRefreshRef.current = requestRefresh;
      return;
    }

    refreshInFlightRef.current = true;
    void Promise.resolve()
      .then(requestRefresh)
      .catch(error => {
        console.error('Failed to resynchronize workflow execution:', error);
      })
      .finally(() => {
        refreshInFlightRef.current = false;
        const queuedRefresh = queuedRefreshRef.current;
        queuedRefreshRef.current = null;
        if (queuedRefresh && enabledRef.current && document.visibilityState !== 'hidden') {
          runRefresh(queuedRefresh);
        }
      });
  }, []);

  useEffect(() => {
    enabledRef.current = enabled;
    if (!enabled) return;
    return () => {
      enabledRef.current = false;
      queuedRefreshRef.current = null;
    };
  }, [enabled]);

  useEffect(() => {
    if (!enabled) return;
    return onConnectionReady(() => runRefresh(reconnectRefreshRef.current));
  }, [enabled, runRefresh]);

  useEffect(() => {
    if (!enabled) return;

    const isActive = isExecutionActive(status);
    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible' && isActive) runRefresh();
    };

    document.addEventListener('visibilitychange', handleVisibilityChange);
    if (!isActive) return () => document.removeEventListener('visibilitychange', handleVisibilityChange);

    const intervalId = window.setInterval(() => {
      if (document.visibilityState !== 'hidden') runRefresh();
    }, RESYNC_INTERVAL_MS);

    return () => {
      window.clearInterval(intervalId);
      document.removeEventListener('visibilitychange', handleVisibilityChange);
    };
  }, [enabled, runRefresh, status]);

  return useCallback(() => runRefresh(), [runRefresh]);
};

export default useWorkflowExecutionResync;
