import { getToken } from './authService';

const API_BASE_URL = `${import.meta.env.VITE_API_URL}/v1/ai-usage`;

const getAuthHeaders = () => ({
  'Content-Type': 'application/json',
  'Authorization': `Bearer ${getToken() || ''}`
});

export interface AIUsageRecord {
  id: string;
  jobId: string | null;
  agentId: string | null;
  workspaceId: string | null;
  model: string;
  provider: number; // 0=CopilotCli, 1=AzureOpenAI, 2=Ollama
  inputTokens: number | null;
  outputTokens: number | null;
  reasoningTokens: number | null;
  cacheReadTokens: number | null;
  cacheWriteTokens: number | null;
  nanoAiu: number | null;
  estimatedCostUsd: number | null;
  apiCallDurationMs: number | null;
  linesAdded: number | null;
  linesRemoved: number | null;
  filesModified: string | null;
  initiator: string | null;
  createdAt: string;
}

export interface AIUsageSummary {
  totalEstimatedCostUsd: number;
  totalNanoAiu: number;
  totalInputTokens: number;
  totalOutputTokens: number;
  totalRecords: number;
}

export const getAIUsage = async (from?: Date, to?: Date, workspaceId?: string): Promise<AIUsageRecord[]> => {
  const params = new URLSearchParams();
  if (from) params.set('from', from.toISOString());
  if (to) params.set('to', to.toISOString());
  if (workspaceId) params.set('workspaceId', workspaceId);
  const response = await fetch(`${API_BASE_URL}?${params}`, { headers: getAuthHeaders() });
  if (!response.ok) throw new Error('Failed to fetch AI usage');
  return response.json();
};

export const getAIUsageByJob = async (jobId: string): Promise<AIUsageRecord[]> => {
  const response = await fetch(`${API_BASE_URL}/job/${jobId}`, { headers: getAuthHeaders() });
  if (!response.ok) throw new Error('Failed to fetch AI usage for job');
  return response.json();
};

export const getAIUsageSummary = async (from?: Date, to?: Date, workspaceId?: string): Promise<AIUsageSummary> => {
  const params = new URLSearchParams();
  if (from) params.set('from', from.toISOString());
  if (to) params.set('to', to.toISOString());
  if (workspaceId) params.set('workspaceId', workspaceId);
  const response = await fetch(`${API_BASE_URL}/summary?${params}`, { headers: getAuthHeaders() });
  if (!response.ok) throw new Error('Failed to fetch AI usage summary');
  return response.json();
};

export const PROVIDER_LABELS: Record<number, string> = {
  0: 'Copilot CLI',
  1: 'Azure OpenAI',
  2: 'Ollama',
};
