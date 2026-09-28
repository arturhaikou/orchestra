import { useState, useEffect, useCallback, useRef } from 'react';
import { JobStatus, JobSummary } from '../types';
import { getJobs } from '../services/jobService';

export const useJobs = (workspaceId: string, statusFilter?: JobStatus) => {
  const [items, setItems] = useState<JobSummary[]>([]);
  const [total, setTotal] = useState(0);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestId = useRef(0);

  const fetchJobs = useCallback(async () => {
    const currentRequestId = ++requestId.current;
    try {
      setIsLoading(true);
      const result = await getJobs(workspaceId, statusFilter);
      if (currentRequestId !== requestId.current) return;
      setItems(result.items);
      setTotal(result.total);
      setError(null);
    } catch {
      if (currentRequestId === requestId.current) setError('Failed to load jobs');
    } finally {
      if (currentRequestId === requestId.current) setIsLoading(false);
    }
  }, [workspaceId, statusFilter]);

  useEffect(() => {
    fetchJobs();
  }, [fetchJobs]);

  return { items, setItems, total, isLoading, error, refetch: fetchJobs };
};
