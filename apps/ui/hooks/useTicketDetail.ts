import { useState, useEffect, useCallback, useRef } from 'react';
import { getTicketById } from '../services/ticketService';
import type { Ticket, TicketStatusChangedEvent } from '../types';
import { onConnectionReady, onTicketStatusChanged } from '../services/signalRService';

interface UseTicketDetailReturn {
  ticket: Ticket | null;
  isLoading: boolean;
  loadError: string | null;
}

export const useTicketDetail = (
  workspaceId: string | undefined,
  ticketId: string | undefined
): UseTicketDetailReturn => {
  const [ticket, setTicket] = useState<Ticket | null>(null);
  const [isLoading, setIsLoading] = useState(true);
  const [loadError, setLoadError] = useState<string | null>(null);
  const requestId = useRef(0);
  const initialLoadPending = useRef(false);
  const refreshAfterInitialLoad = useRef(false);

  const refreshTicket = useCallback(async () => {
    if (!workspaceId || !ticketId) return;
    if (initialLoadPending.current) {
      refreshAfterInitialLoad.current = true;
      return;
    }

    const currentRequestId = ++requestId.current;
    try {
      const data = await getTicketById(ticketId);
      if (currentRequestId === requestId.current) {
        setTicket(data);
        setLoadError(null);
      }
    } catch (error) {
      if (currentRequestId === requestId.current)
        console.error('Failed to refresh ticket:', error);
    }
  }, [workspaceId, ticketId]);

  const loadTicket = useCallback(async () => {
    if (!workspaceId || !ticketId) return;
    const currentRequestId = ++requestId.current;
    initialLoadPending.current = true;
    refreshAfterInitialLoad.current = false;
    setIsLoading(true);
    setLoadError(null);
    try {
      const data = await getTicketById(ticketId);
      if (currentRequestId === requestId.current) setTicket(data);
    } catch (error) {
      if (currentRequestId === requestId.current) {
        setLoadError('Failed to load ticket');
      }
    } finally {
      if (currentRequestId === requestId.current) {
        initialLoadPending.current = false;
        setIsLoading(false);
        if (refreshAfterInitialLoad.current) {
          refreshAfterInitialLoad.current = false;
          void refreshTicket();
        }
      }
    }
  }, [workspaceId, ticketId, refreshTicket]);

  useEffect(() => {
    void loadTicket();
    return () => {
      requestId.current += 1;
      initialLoadPending.current = false;
      refreshAfterInitialLoad.current = false;
    };
  }, [loadTicket]);

  useEffect(() => {
    if (!workspaceId || !ticketId) return;
    const unsubscribe = onTicketStatusChanged((event: TicketStatusChangedEvent) => {
      if (event.workspaceId !== workspaceId || event.ticketId !== ticketId) return;
      void refreshTicket();
    });
    const unsubscribeConnectionReady = onConnectionReady(refreshTicket);
    return () => {
      unsubscribe();
      unsubscribeConnectionReady();
    };
  }, [workspaceId, ticketId, refreshTicket]);

  return { ticket, isLoading, loadError };
};
