
import { HubConnection, HubConnectionBuilder, HubConnectionState } from '@microsoft/signalr';
import { getToken } from './authService';
import { ModelPullProgressEvent, ModelPullCompletedEvent, ModelPullFailedEvent, AgentExecutionCompletedEvent, TicketStatusChangedEvent, ConnectionStatus } from '../types';

export type { ConnectionStatus };

export interface GlobalAgentQuestionEvent {
  workspaceId: string;
  workspaceName: string;
  questionId: string;
  ticketId: string | null;
  ticketTitle: string | null;
  agentName: string;
  questionsJson: string;
  createdAt: string;
}

export interface GlobalWorkflowApprovalEvent {
  workspaceId: string;
  workspaceName: string;
  approvalRequestId: string;
  executionId: string;
  ticketId: string;
  ticketTitle: string;
  previousStepOutput: string;
  previousStepName: string;
  createdAt: string;
}

const HUB_URL = `${import.meta.env.VITE_API_URL}/hubs/notifications`;
const WITH_CREDENTIALS = import.meta.env.VITE_SIGNALR_WITH_CREDENTIALS === 'true';

let activeConnection: HubConnection | null = null;
let activeWorkspaceId: string | null = null;
let connectionStatus: ConnectionStatus = 'disconnected';
let connectionStatusHandlers: Set<(status: ConnectionStatus) => void> = new Set();
let executionCompletedHandler: ((event: AgentExecutionCompletedEvent) => void) | null = null;
let ticketStatusChangedHandlers: Set<(event: TicketStatusChangedEvent) => void> = new Set();
let reconnectedHandlers: Set<() => void> = new Set();
let connectionReadyHandlers: Set<() => void> = new Set();
let globalQuestionHandlers: Set<(event: GlobalAgentQuestionEvent) => void> = new Set();
let globalQuestionResolvedHandlers: Set<(event: { questionId: string }) => void> = new Set();
let globalApprovalHandlers: Set<(event: GlobalWorkflowApprovalEvent) => void> = new Set();
let globalApprovalResolvedHandlers: Set<(event: { approvalRequestId: string }) => void> = new Set();
const signalREventHandlers = new Map<string, Set<(event: unknown) => void>>();
const boundSignalREvents = new WeakMap<HubConnection, Set<string>>();

const RETRY_DELAYS = [0, 2000, 5000, 10000, 30000];
const START_RETRY_DELAYS = [0, 2000, 5000];
const RETRY_BASE_DELAY = 2000;
const RETRY_MAX_DELAY = 30000;
let connectionOperation: Promise<void> = Promise.resolve();
let desiredWorkspaceId: string | null = null;
let connectionGeneration = 0;
let retryAttempt = 0;
let retryTimer: ReturnType<typeof setTimeout> | null = null;
let activeAttemptAbortController: AbortController | null = null;
let connectionAttempt: {
  workspaceId: string;
  generation: number;
  promise: Promise<void>;
} | null = null;

const emitConnectionStatus = (status: ConnectionStatus): void => {
  connectionStatus = status;
  connectionStatusHandlers.forEach(handler => handler(status));
};

const enqueueConnectionOperation = (operation: () => Promise<void>): Promise<void> => {
  const nextOperation = connectionOperation.then(operation, operation);
  connectionOperation = nextOperation.catch(() => {});
  return nextOperation;
};

const clearRetryTimer = (): void => {
  if (retryTimer === null) return;
  clearTimeout(retryTimer);
  retryTimer = null;
};

const isCurrentRequest = (workspaceId: string, generation: number): boolean =>
  desiredWorkspaceId === workspaceId && connectionGeneration === generation;

const beginConnectionRequest = (workspaceId: string): number => {
  clearRetryTimer();
  activeAttemptAbortController?.abort();
  activeAttemptAbortController = null;
  connectionGeneration += 1;
  desiredWorkspaceId = workspaceId;
  retryAttempt = 0;
  return connectionGeneration;
};

const bindSignalREvent = (connection: HubConnection, eventName: string): void => {
  let boundEvents = boundSignalREvents.get(connection);
  if (!boundEvents) {
    boundEvents = new Set<string>();
    boundSignalREvents.set(connection, boundEvents);
  }
  if (boundEvents.has(eventName)) return;

  boundEvents.add(eventName);
  connection.on(eventName, (event: unknown) => {
    signalREventHandlers.get(eventName)?.forEach(handler => handler(event));
  });
};

const subscribeToSignalREvent = <T>(
  eventName: string,
  handler: (event: T) => void,
): (() => void) => {
  const registeredHandler = (event: unknown) => handler(event as T);
  let handlers = signalREventHandlers.get(eventName);
  if (!handlers) {
    handlers = new Set<(event: unknown) => void>();
    signalREventHandlers.set(eventName, handlers);
  }
  handlers.add(registeredHandler);
  if (activeConnection) bindSignalREvent(activeConnection, eventName);

  return () => {
    handlers?.delete(registeredHandler);
    if (handlers?.size === 0) signalREventHandlers.delete(eventName);
  };
};

const replaceSignalREventHandler = <T>(
  eventName: string,
  handler: (event: T) => void,
): void => {
  signalREventHandlers.get(eventName)?.clear();
  subscribeToSignalREvent(eventName, handler);
};

const stopActiveConnection = async (connection: HubConnection): Promise<void> => {
  const workspaceId = activeConnection === connection ? activeWorkspaceId : null;
  if (activeConnection === connection) {
    activeConnection = null;
    activeWorkspaceId = null;
    emitConnectionStatus('disconnected');
  }

  if (connection.state === HubConnectionState.Connected) {
    try {
      if (workspaceId) await connection.invoke('LeaveWorkspaceGroup', workspaceId);
    } catch (err) {
      console.error('SignalR: Failed to leave workspace group:', err);
    }
  }

  await connection.stop();
};

const startWithRetry = async (
  connection: HubConnection,
  signal: AbortSignal,
): Promise<void> => {
  let lastError: unknown;
  for (const delay of START_RETRY_DELAYS) {
    if (signal.aborted) return;
    if (delay > 0) {
      await new Promise<void>((resolve, reject) => {
        const timer = setTimeout(() => {
          signal.removeEventListener('abort', abort);
          resolve();
        }, delay);
        const abort = () => {
          clearTimeout(timer);
          reject(new Error('SignalR connection attempt cancelled'));
        };
        signal.addEventListener('abort', abort, { once: true });
      }).catch(err => {
        if (signal.aborted) return;
        throw err;
      });
    }
    if (signal.aborted) return;
    try {
      await connection.start();
      if (signal.aborted) return;
      return;
    } catch (err) {
      if (signal.aborted) return;
      lastError = err;
      console.error('SignalR: Failed to start connection; retrying:', err);
    }
  }
  throw lastError;
};

const joinGroups = async (connection: HubConnection, workspaceId: string): Promise<void> => {
  await connection.invoke('JoinWorkspaceGroup', workspaceId);
  await connection.invoke('JoinUserGroup');
};

const connectCore = async (workspaceId: string, generation: number): Promise<void> => {
  if (!isCurrentRequest(workspaceId, generation)) return;
  clearRetryTimer();
  if (activeConnection?.state === HubConnectionState.Connected && activeWorkspaceId === workspaceId) return;
  if (
    activeConnection &&
    activeWorkspaceId === workspaceId &&
    activeConnection.state !== HubConnectionState.Disconnected
  ) {
    return;
  }

  if (activeConnection) await stopActiveConnection(activeConnection);
  if (!isCurrentRequest(workspaceId, generation)) return;

  const connection = new HubConnectionBuilder()
    .withUrl(HUB_URL, {
      accessTokenFactory: () => getToken() ?? '',
      withCredentials: WITH_CREDENTIALS,
    })
    .withAutomaticReconnect(RETRY_DELAYS)
    .build();

  connection.onreconnecting(() => {
    if (activeConnection !== connection || !desiredWorkspaceId) return;
    emitConnectionStatus('reconnecting');
  });

  connection.onreconnected(async () => {
    await enqueueConnectionOperation(async () => {
      if (activeConnection !== connection || !desiredWorkspaceId) return;
      const currentWorkspaceId = desiredWorkspaceId;
      try {
        await joinGroups(connection, currentWorkspaceId);
      } catch (err) {
        console.error('SignalR: Failed to re-join groups after reconnect:', err);
        if (activeConnection === connection && desiredWorkspaceId === currentWorkspaceId) {
          const retryGeneration = connectionGeneration;
          await stopActiveConnection(connection).catch(stopError => {
            console.error('SignalR: Failed to stop connection after group rejoin failure:', stopError);
          });
          scheduleRetry(currentWorkspaceId, retryGeneration);
        }
        return;
      }
      if (activeConnection !== connection || desiredWorkspaceId !== currentWorkspaceId) return;
      activeWorkspaceId = currentWorkspaceId;
      retryAttempt = 0;
      emitConnectionStatus('connected');
      reconnectedHandlers.forEach(h => h());
      connectionReadyHandlers.forEach(h => h());
    }).catch(err => {
      console.error('SignalR: Failed to process reconnect:', err);
    });
  });

  connection.onclose(() => {
    if (activeConnection !== connection) return;
    activeConnection = null;
    activeWorkspaceId = null;
    if (desiredWorkspaceId) {
      scheduleRetry(desiredWorkspaceId, connectionGeneration);
    } else {
      emitConnectionStatus('disconnected');
    }
  });

  connection.on('AgentExecutionCompleted', (event: AgentExecutionCompletedEvent) => {
    if (event.workspaceId !== activeWorkspaceId) return;
    executionCompletedHandler?.(event);
  });

  connection.on('TicketStatusChanged', (event: TicketStatusChangedEvent) => {
    if (event.workspaceId !== activeWorkspaceId) return;
    ticketStatusChangedHandlers.forEach(h => h(event));
  });

  connection.on('GlobalAgentQuestionAsked', (event: GlobalAgentQuestionEvent) => {
    globalQuestionHandlers.forEach(h => h(event));
  });

  connection.on('GlobalAgentQuestionResolved', (event: { questionId: string }) => {
    globalQuestionResolvedHandlers.forEach(h => h(event));
  });

  connection.on('GlobalWorkflowApprovalRequested', (event: GlobalWorkflowApprovalEvent) => {
    globalApprovalHandlers.forEach(h => h(event));
  });

  connection.on('GlobalWorkflowApprovalDecided', (event: { approvalRequestId: string }) => {
    globalApprovalResolvedHandlers.forEach(h => h(event));
  });

  activeConnection = connection;
  activeWorkspaceId = workspaceId;
  for (const eventName of signalREventHandlers.keys()) {
    bindSignalREvent(connection, eventName);
  }

  const abortController = new AbortController();
  activeAttemptAbortController = abortController;
  try {
    await startWithRetry(connection, abortController.signal);
    if (!isCurrentRequest(workspaceId, generation)) return;
    await joinGroups(connection, workspaceId);
    if (!isCurrentRequest(workspaceId, generation)) return;
  } catch (err) {
    if (activeConnection === connection) {
      activeConnection = null;
      activeWorkspaceId = null;
    }
    try {
      await connection.stop();
    } catch (stopError) {
      console.error('SignalR: Failed to stop unsuccessful connection:', stopError);
    }
    if (!isCurrentRequest(workspaceId, generation)) return;
    console.error('SignalR: Failed to establish connection and join groups:', err);
    throw err;
  } finally {
    if (activeAttemptAbortController === abortController) activeAttemptAbortController = null;
  }

  if (activeConnection !== connection || !isCurrentRequest(workspaceId, generation)) return;
  retryAttempt = 0;
  emitConnectionStatus('connected');
  connectionReadyHandlers.forEach(h => h());
};

const runConnectionAttempt = (workspaceId: string, generation: number): Promise<void> => {
  const promise = enqueueConnectionOperation(() => connectCore(workspaceId, generation));
  const attempt = { workspaceId, generation, promise };
  connectionAttempt = attempt;
  void promise.then(
    () => {
      if (connectionAttempt === attempt) connectionAttempt = null;
    },
    () => {
      if (connectionAttempt === attempt) connectionAttempt = null;
    },
  );
  return promise;
};

const scheduleRetry = (workspaceId: string, generation: number): void => {
  if (!isCurrentRequest(workspaceId, generation) || retryTimer !== null) return;

  emitConnectionStatus('reconnecting');
  const backoff = Math.min(RETRY_BASE_DELAY * 2 ** retryAttempt, RETRY_MAX_DELAY);
  retryAttempt += 1;
  const delay = Math.floor(backoff * (0.5 + Math.random() * 0.5));
  retryTimer = setTimeout(() => {
    retryTimer = null;
    if (!isCurrentRequest(workspaceId, generation)) return;

    const attempt = runConnectionAttempt(workspaceId, generation);
    void attempt.catch(err => {
      if (!isCurrentRequest(workspaceId, generation)) return;
      console.error('SignalR: Retrying connection after failure:', err);
      scheduleRetry(workspaceId, generation);
    });
  }, delay);
};

export const connect = (workspaceId: string): Promise<void> => {
  if (desiredWorkspaceId === workspaceId) {
    if (connectionAttempt?.generation === connectionGeneration) return connectionAttempt.promise;
    if (retryTimer !== null) return Promise.resolve();
    if (
      activeConnection &&
      activeWorkspaceId === workspaceId &&
      activeConnection.state !== HubConnectionState.Disconnected
    ) {
      return Promise.resolve();
    }
  }

  const generation = beginConnectionRequest(workspaceId);
  const attempt = runConnectionAttempt(workspaceId, generation);
  return attempt.catch(err => {
    if (isCurrentRequest(workspaceId, generation)) scheduleRetry(workspaceId, generation);
    throw err;
  });
};

const disconnectCore = async (workspaceId: string): Promise<void> => {
  if (!activeConnection || activeWorkspaceId !== workspaceId) return;
  const connection = activeConnection;
  await stopActiveConnection(connection);
};

export const disconnect = (workspaceId: string): Promise<void> => {
  if (desiredWorkspaceId === workspaceId) {
    clearRetryTimer();
    activeAttemptAbortController?.abort();
    activeAttemptAbortController = null;
    desiredWorkspaceId = null;
    connectionGeneration += 1;
    retryAttempt = 0;
  }

  return enqueueConnectionOperation(async () => {
    await disconnectCore(workspaceId);
    if (
      desiredWorkspaceId === null &&
      activeConnection === null &&
      connectionStatus !== 'disconnected'
    ) {
      emitConnectionStatus('disconnected');
    }
  });
};

export const switchWorkspace = (fromId: string, toId: string): Promise<void> => {
  if (fromId === toId) return Promise.resolve();
  const generation = beginConnectionRequest(toId);
  const operation = enqueueConnectionOperation(async () => {
    if (!isCurrentRequest(toId, generation)) return;
    if (!activeConnection || activeConnection.state !== HubConnectionState.Connected || activeWorkspaceId !== fromId) {
      await disconnectCore(fromId);
      await connectCore(toId, generation);
      return;
    }

    const connection = activeConnection;
    try {
      await connection.invoke('LeaveWorkspaceGroup', fromId);
    } catch (err) {
      console.error('SignalR: Failed to leave workspace group:', err);
    }

    if (!isCurrentRequest(toId, generation)) return;
    activeWorkspaceId = toId;
    try {
      await connection.invoke('JoinWorkspaceGroup', toId);
      if (activeConnection === connection && isCurrentRequest(toId, generation)) {
        connectionReadyHandlers.forEach(h => h());
      }
    } catch (err) {
      console.error('SignalR: Failed to join new workspace group:', err);
      await stopActiveConnection(connection);
      await connectCore(toId, generation);
    }
  });

  return operation.catch(err => {
    if (isCurrentRequest(toId, generation)) scheduleRetry(toId, generation);
    throw err;
  });
};

export const onModelPullProgress = (handler: (event: ModelPullProgressEvent) => void): void => {
  replaceSignalREventHandler('ModelPullProgress', handler);
};

export const onModelPullCompleted = (handler: (event: ModelPullCompletedEvent) => void): void => {
  replaceSignalREventHandler('ModelPullCompleted', handler);
};

export const onModelPullFailed = (handler: (event: ModelPullFailedEvent) => void): void => {
  replaceSignalREventHandler('ModelPullFailed', handler);
};

export const onAgentExecutionCompleted = (handler: (event: AgentExecutionCompletedEvent) => void): void => {
  executionCompletedHandler = handler;
};

export const offAgentExecutionCompleted = (): void => {
  executionCompletedHandler = null;
};

export const onTicketStatusChanged = (handler: (event: TicketStatusChangedEvent) => void): (() => void) => {
  ticketStatusChangedHandlers.add(handler);
  return () => ticketStatusChangedHandlers.delete(handler);
};

export const offTicketStatusChanged = (): void => {
  ticketStatusChangedHandlers.clear();
};

export const onReconnected = (handler: () => void): (() => void) => {
  reconnectedHandlers.add(handler);
  return () => reconnectedHandlers.delete(handler);
};

export const onConnectionReady = (handler: () => void): (() => void) => {
  connectionReadyHandlers.add(handler);
  if (connectionStatus === 'connected') handler();
  return () => connectionReadyHandlers.delete(handler);
};

export const offReconnected = (): void => {
  reconnectedHandlers.clear();
};

export const onConnectionStatusChange = (handler: (status: ConnectionStatus) => void): (() => void) => {
  connectionStatusHandlers.add(handler);
  return () => connectionStatusHandlers.delete(handler);
};

export const getConnectionStatus = (): ConnectionStatus => {
  return connectionStatus;
};

export const onJobCreated = (handler: (data: unknown) => void): (() => void) => {
  return subscribeToSignalREvent('JobCreated', handler);
};

export const onJobStatusChanged = (handler: (data: any) => void): (() => void) => {
  return subscribeToSignalREvent('JobStatusChanged', handler);
};

export const onJobStepAdded = (handler: (data: any) => void): (() => void) => {
  return subscribeToSignalREvent('JobStepAdded', handler);
};

export const onAgentQuestionAsked = (handler: (data: { workspaceId: string; questionId: string }) => void): (() => void) => {
  return subscribeToSignalREvent('AgentQuestionAsked', handler);
};

export const onAgentQuestionResolved = (handler: (data: { workspaceId: string; questionId: string }) => void): (() => void) => {
  return subscribeToSignalREvent('AgentQuestionResolved', handler);
};

export interface WorkflowStepStartedEvent {
  workflowExecutionId: string;
  ticketId: string;
  stepIndex: number;
}

export interface WorkflowStepCompletedEvent {
  workflowExecutionId: string;
  ticketId: string;
  stepIndex: number;
  status: string;
}

export interface WorkflowExecutionStatusChangedEvent {
  workflowExecutionId: string;
  ticketId: string;
  status: string;
}

export interface WorkflowStepJobAssignedEvent {
  workflowExecutionId: string;
  ticketId: string;
  stepIndex: number;
  jobId: string;
}

export interface WorkflowTicketSwitchedEvent {
  workspaceId: string;
  workflowExecutionId: string;
  workflowId: string;
  previousTicketId: string;
  newTicketId: string;
  externalTicketKey: string;
}

export const onWorkflowStepStarted = (handler: (event: WorkflowStepStartedEvent) => void): (() => void) => {
  return subscribeToSignalREvent('WorkflowStepStarted', handler);
};

export const onWorkflowStepCompleted = (handler: (event: WorkflowStepCompletedEvent) => void): (() => void) => {
  return subscribeToSignalREvent('WorkflowStepCompleted', handler);
};

export const onWorkflowExecutionStatusChanged = (handler: (event: WorkflowExecutionStatusChangedEvent) => void): (() => void) => {
  return subscribeToSignalREvent('WorkflowExecutionStatusChanged', handler);
};

export const onWorkflowStepJobAssigned = (handler: (event: WorkflowStepJobAssignedEvent) => void): (() => void) => {
  return subscribeToSignalREvent('WorkflowStepJobAssigned', handler);
};

export const onWorkflowTicketSwitched = (handler: (event: WorkflowTicketSwitchedEvent) => void): (() => void) => {
  return subscribeToSignalREvent('WorkflowTicketSwitched', handler);
};

export const onGlobalAgentQuestionAsked = (handler: (event: GlobalAgentQuestionEvent) => void): (() => void) => {
  globalQuestionHandlers.add(handler);
  return () => globalQuestionHandlers.delete(handler);
};

export const onGlobalAgentQuestionResolved = (handler: (event: { questionId: string }) => void): (() => void) => {
  globalQuestionResolvedHandlers.add(handler);
  return () => globalQuestionResolvedHandlers.delete(handler);
};

export const onAIUsageUpdated = (handler: () => void): (() => void) => {
  return subscribeToSignalREvent('AIUsageUpdated', handler);
};

export const onGlobalWorkflowApprovalRequested = (handler: (event: GlobalWorkflowApprovalEvent) => void): (() => void) => {
  globalApprovalHandlers.add(handler);
  return () => globalApprovalHandlers.delete(handler);
};

export const onGlobalWorkflowApprovalResolved = (handler: (event: { approvalRequestId: string }) => void): (() => void) => {
  globalApprovalResolvedHandlers.add(handler);
  return () => globalApprovalResolvedHandlers.delete(handler);
};
