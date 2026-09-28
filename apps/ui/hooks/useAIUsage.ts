import { useState, useEffect, useCallback } from 'react';
import { AIUsageRecord, AIUsageSummary, getAIUsage, getAIUsageSummary } from '../services/aiUsageService';
import { onAIUsageUpdated, onConnectionReady } from '../services/signalRService';

export const useAIUsage = (from?: Date, to?: Date, workspaceId?: string) => {
  const [records, setRecords] = useState<AIUsageRecord[]>([]);
  const [summary, setSummary] = useState<AIUsageSummary | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const fetchAll = useCallback(async () => {
    try {
      setIsLoading(true);
      const [recs, sum] = await Promise.all([
        getAIUsage(from, to, workspaceId),
        getAIUsageSummary(from, to, workspaceId),
      ]);
      setRecords(recs);
      setSummary(sum);
      setError(null);
    } catch {
      setError('Failed to load AI usage data');
    } finally {
      setIsLoading(false);
    }
  }, [from?.toISOString(), to?.toISOString(), workspaceId]);

  useEffect(() => {
    fetchAll();
  }, [fetchAll]);

  useEffect(() => {
    return onAIUsageUpdated(() => fetchAll());
  }, [fetchAll]);

  useEffect(() => onConnectionReady(() => fetchAll()), [fetchAll]);

  return { records, summary, isLoading, error, refetch: fetchAll };
};

export const useAIUsageByJob = (jobId: string) => {
  const [records, setRecords] = useState<AIUsageRecord[]>([]);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const fetchRecords = useCallback(async () => {
    if (!jobId) return;
    try {
      setIsLoading(true);
      const { getAIUsageByJob } = await import('../services/aiUsageService');
      const data = await getAIUsageByJob(jobId);
      setRecords(data);
      setError(null);
    } catch {
      setError('Failed to load AI usage for this job');
    } finally {
      setIsLoading(false);
    }
  }, [jobId]);

  useEffect(() => {
    fetchRecords();
  }, [fetchRecords]);

  useEffect(() => {
    return onAIUsageUpdated(() => fetchRecords());
  }, [fetchRecords]);

  useEffect(() => onConnectionReady(() => fetchRecords()), [fetchRecords]);

  return { records, isLoading, error };
};
