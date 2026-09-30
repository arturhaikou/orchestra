import { useState, useEffect, useCallback, useRef } from 'react';
import { JobStatus, JobSummary } from '../types';
import { getJobs } from '../services/jobService';

export const useJobs = (workspaceId: string, statusFilter?: JobStatus) => {
  const pageSize = 20;
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<JobSummary[]>([]);
  const [total, setTotal] = useState(0);
  const [isLoading, setIsLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestId = useRef(0);

  useEffect(() => {
    setPage(1);
  }, [workspaceId, statusFilter]);

  const fetchJobs = useCallback(async () => {
    const currentRequestId = ++requestId.current;
    try {
      setIsLoading(true);
      const result = await getJobs(workspaceId, statusFilter, page, pageSize);
      if (currentRequestId !== requestId.current) return;
      setItems(result.items);
      setTotal(result.total);
      const resultTotalPages = Math.max(1, Math.ceil(result.total / pageSize));
      if (page > resultTotalPages) setPage(resultTotalPages);
      setError(null);
    } catch {
      if (currentRequestId === requestId.current) setError('Failed to load jobs');
    } finally {
      if (currentRequestId === requestId.current) setIsLoading(false);
    }
  }, [page, pageSize, workspaceId, statusFilter]);

  useEffect(() => {
    fetchJobs();
  }, [fetchJobs]);

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  return {
    items,
    setItems,
    total,
    page,
    pageSize,
    totalPages,
    setPage: (nextPage: number) => setPage(Math.max(1, nextPage)),
    isLoading,
    error,
    refetch: fetchJobs,
  };
};
