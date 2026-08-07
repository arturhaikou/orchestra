import React, { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Loader2, AlertTriangle, Cloud, Server, Terminal, CheckCircle2, Pencil } from 'lucide-react';
import { SiGithubcopilot } from '@icons-pack/react-simple-icons';
import ProviderConfigModal, {
  ApiProviderModalResult,
  CliProviderModalResult,
  ProviderCardSelectorOutput,
} from '../ProviderConfigModal';
import { createWorkspace, createWorkspaceWithProvider } from '../../services/workspaceService';
import { createCliIntegration } from '../../services/cliIntegrationService';
import { Workspace, AiCliProviderType } from '../../types';

interface CreateWorkspacePageProps {
  /** True when the authenticated user already has at least one workspace. Controls Cancel visibility. */
  hasExistingWorkspaces: boolean;
  /** Called with the newly created workspace so App.tsx can update global workspace state. */
  onWorkspaceCreated: (workspace: Workspace) => void;
}

const CreateWorkspacePage: React.FC<CreateWorkspacePageProps> = ({
  hasExistingWorkspaces,
  onWorkspaceCreated,
}) => {
  const navigate = useNavigate();

  // ── Section 1: Workspace Name ─────────────────────────────────────────────
  const [workspaceName, setWorkspaceName] = useState('');

  // ── Section 2: Provider selection ─────────────────────────────────────────
  // Both providers can now be selected independently
  const [providerOutput, setProviderOutput] = useState<ProviderCardSelectorOutput | null>(null);
  const [cliProviderOutput, setCliProviderOutput] = useState<CliProviderModalResult | null>(null);
  const [isConfigModalOpen, setIsConfigModalOpen] = useState(false);
  const [providerMode, setProviderMode] = useState<'api' | 'cli'>('api'); // Tracks which modal to open

  // ── Section 3: AI Features (part of API provider config) ──────────────────
  const [isAiSummarizationEnabled, setIsAiSummarizationEnabled] = useState(false);
  const [isCustomerSatisfactionAnalysisEnabled, setIsCustomerSatisfactionAnalysisEnabled] = useState(false);
  const [selectedAiSummarizationModel, setSelectedAiSummarizationModel] = useState<string | undefined>();
  const [selectedCustomerSatisfactionAnalysisModel, setSelectedCustomerSatisfactionAnalysisModel] = useState<string | undefined>();

  // ── Form-level state ──────────────────────────────────────────────────────
  const [isProcessing, setIsProcessing] = useState(false);
  const [submitError, setSubmitError] = useState<string | null>(null);

  // ── Derived validity ─────────────────────────────────────────────────────
  const trimmedName = workspaceName.trim();
  const isNameValid = trimmedName.length >= 2 && trimmedName.length <= 100;
  const isApiProviderValid = providerOutput !== null && providerOutput.isValid;
  const isCliProviderValid = cliProviderOutput !== null && cliProviderOutput.isValid;
  // Require at least one provider to be valid (either API, CLI, or both)
  const isProviderValid = isApiProviderValid || isCliProviderValid;
  const isFormValid = isNameValid && isProviderValid;

  // ── Handlers ─────────────────────────────────────────────────────────────
  const handleOpenConfigModal = (mode: 'api' | 'cli') => {
    setProviderMode(mode);
    setIsConfigModalOpen(true);
  };

  const handleApiProviderSaved = (result: ApiProviderModalResult) => {
    setProviderMode('api');
    setProviderOutput(result);
    setIsAiSummarizationEnabled(result.isAiSummarizationEnabled);
    setIsCustomerSatisfactionAnalysisEnabled(result.isCustomerSatisfactionAnalysisEnabled);
    setSelectedAiSummarizationModel(result.aiSummarizationModelId);
    setSelectedCustomerSatisfactionAnalysisModel(result.customerSatisfactionAnalysisModelId);
    // Don't clear CLI provider - allow both to coexist
    setIsConfigModalOpen(false);
  };

  const handleCliProviderSaved = (result: CliProviderModalResult) => {
    setProviderMode('cli');
    setCliProviderOutput(result);
    // Don't clear API provider - allow both to coexist
    setIsConfigModalOpen(false);
  };

  const handleCancelConfigModal = () => {
    setIsConfigModalOpen(false);
  };

  const createCliProviderForWorkspace = async (workspaceId: string) => {
    if (!cliProviderOutput) return;

    await createCliIntegration({
      workspaceId,
      name: cliProviderOutput.name.trim(),
      provider: AiCliProviderType.GITHUB_COPILOT,
      credential: cliProviderOutput.useLoggedInUser ? undefined : cliProviderOutput.credential.trim(),
      useLoggedInUser: cliProviderOutput.useLoggedInUser,
      workingDirectory: cliProviderOutput.workingDirectory.trim(),
      cliPath: cliProviderOutput.cliPath.trim() || null,
    });
  };

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!isFormValid) return;

    setIsProcessing(true);
    setSubmitError(null);

    try {
      let workspace: Workspace;

      // Create workspace with API provider if it's configured
      if (providerOutput?.isValid) {
        workspace = await createWorkspaceWithProvider(
          trimmedName,
          providerOutput.providerType,
          {
            endpoint: providerOutput.endpoint,
            apiKey: providerOutput.apiKey,
          },
          providerOutput.defaultModelId ?? '',
          isAiSummarizationEnabled,
          isCustomerSatisfactionAnalysisEnabled,
          isAiSummarizationEnabled ? selectedAiSummarizationModel : undefined,
          isCustomerSatisfactionAnalysisEnabled ? selectedCustomerSatisfactionAnalysisModel : undefined,
        );
      } else {
        // Create workspace without provider (CLI-only case)
        workspace = await createWorkspace(trimmedName);
      }

      // Create CLI integration if it's configured
      if (cliProviderOutput?.isValid) {
        await createCliProviderForWorkspace(workspace.id);
      }

      onWorkspaceCreated(workspace);
      navigate('/');
    } catch (error) {
      const message = error instanceof Error ? error.message : 'Failed to create workspace.';
      setSubmitError(message);
    } finally {
      setIsProcessing(false);
    }
  };

  const handleCancel = () => {
    navigate(-1);
  };

  // ── Render ────────────────────────────────────────────────────────────────
  return (
    <div className="max-w-2xl mx-auto py-8">
      <div className="bg-surface border border-border rounded-xl shadow-xl shadow-primary/5 overflow-hidden">

        {/* Page header */}
        <div className="px-6 py-4 border-b border-border-elevated bg-surfaceHighlight/50">
          <h2 className="text-xl font-bold text-text">
            {hasExistingWorkspaces ? 'New Workspace' : 'Welcome to Orchestra'}
          </h2>
          <p className="text-sm text-textMuted mt-0.5">
            Configure your workspace and AI provider.
          </p>
        </div>

        <form onSubmit={handleSubmit} className="p-6 space-y-6">

          {/* ── Section 1: Workspace Name ── */}
          <div className="space-y-1.5">
            <label className="text-[10px] font-semibold text-textMuted uppercase tracking-widest">
              Workspace Name
            </label>
            <input
              type="text"
              value={workspaceName}
              onChange={(e) => setWorkspaceName(e.target.value)}
              placeholder="e.g., Engineering Alpha"
              maxLength={100}
              className="w-full bg-background border border-border rounded-md px-3 py-2 text-sm text-text focus:outline-none focus:border-primary shadow-sm"
              autoFocus
            />
            {workspaceName.trim().length > 0 && !isNameValid && (
              <p className="text-xs text-red-400">
                Name must be between 2 and 100 characters.
              </p>
            )}
          </div>

          {/* ── Section 2: Choose AI Provider ── */}
          <div className="space-y-3 border-t border-border pt-5">
            <div>
              <h3 className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
                Choose AI Provider
              </h3>
              <p className="text-xs text-textMuted mt-0.5">
                Required. Select and configure at least one provider for this workspace. You can choose API provider, CLI provider, or both.
              </p>
            </div>

            <div className="grid grid-cols-2 gap-3">
              {/* API Provider Card */}
              <button
                type="button"
                onClick={() => handleOpenConfigModal('api')}
                className={`relative p-4 rounded-lg border text-left transition-all focus:outline-none focus-visible:ring-2 focus-visible:ring-primary ${
                  providerOutput?.isValid
                    ? 'border-primary bg-primary/10 shadow-md shadow-primary/10'
                    : 'border-border bg-surfaceHighlight/30 hover:border-primary/50 hover:bg-surfaceHighlight/50'
                }`}
              >
                {providerOutput?.isValid && (
                  <CheckCircle2 className="absolute top-2 right-2 w-4 h-4 text-primary" />
                )}
                <Cloud className="w-5 h-5 text-primary mb-2" />
                <p className="text-sm font-semibold text-text">API Provider</p>
                <p className="text-[10px] text-textMuted mt-0.5">Azure OpenAI, Ollama</p>
                <div className="mt-3">
                  {providerOutput?.isValid ? (
                    <span className="inline-flex items-center gap-1 text-xs text-primary font-medium">
                      <Pencil className="w-3 h-3" /> Change / Configure
                    </span>
                  ) : (
                    <span className="text-xs text-textMuted">Choose Provider</span>
                  )}
                </div>
              </button>

              {/* CLI Provider Card */}
              <button
                type="button"
                onClick={() => handleOpenConfigModal('cli')}
                className={`relative p-4 rounded-lg border text-left transition-all focus:outline-none focus-visible:ring-2 focus-visible:ring-primary ${
                  cliProviderOutput?.isValid
                    ? 'border-primary bg-primary/10 shadow-md shadow-primary/10'
                    : 'border-border bg-surfaceHighlight/30 hover:border-primary/50 hover:bg-surfaceHighlight/50'
                }`}
              >
                {cliProviderOutput?.isValid && (
                  <CheckCircle2 className="absolute top-2 right-2 w-4 h-4 text-primary" />
                )}
                <Terminal className="w-5 h-5 text-primary mb-2" />
                <p className="text-sm font-semibold text-text">CLI Provider</p>
                <p className="text-[10px] text-textMuted mt-0.5">GitHub Copilot</p>
                <div className="mt-3">
                  {cliProviderOutput?.isValid ? (
                    <span className="inline-flex items-center gap-1 text-xs text-primary font-medium">
                      <Pencil className="w-3 h-3" /> Change / Configure
                    </span>
                  ) : (
                    <span className="text-xs text-textMuted">Choose Provider</span>
                  )}
                </div>
              </button>
            </div>

            {/* Selected providers summary */}
            <div className="space-y-3">
              {providerOutput?.isValid && (
                <div className="bg-surfaceHighlight/30 border border-border rounded-lg p-4 space-y-1">
                  <div className="flex items-center gap-2 text-sm font-medium text-text">
                    {providerOutput.providerType === 'AzureOpenAI' ? <Cloud className="w-4 h-4 text-primary" /> : <Server className="w-4 h-4 text-primary" />}
                    {providerOutput.providerType === 'AzureOpenAI' ? 'Azure OpenAI' : 'Ollama'}
                  </div>
                  {providerOutput.endpoint && (
                    <p className="text-xs text-textMuted truncate">Endpoint: {providerOutput.endpoint}</p>
                  )}
                  <p className="text-xs text-textMuted">Default model: {providerOutput.defaultModelId}</p>
                  {(isAiSummarizationEnabled || isCustomerSatisfactionAnalysisEnabled) && (
                    <div className="text-xs text-textMuted pt-1">
                      AI Features:
                      {isAiSummarizationEnabled && ' AI Summarization'}
                      {isAiSummarizationEnabled && isCustomerSatisfactionAnalysisEnabled && ','}
                      {isCustomerSatisfactionAnalysisEnabled && ' Customer Satisfaction Analysis'}
                    </div>
                  )}
                </div>
              )}

              {cliProviderOutput?.isValid && (
                <div className="bg-surfaceHighlight/30 border border-border rounded-lg p-4 space-y-1">
                  <div className="flex items-center gap-2 text-sm font-medium text-text">
                    <SiGithubcopilot size={16} color="#E8E8E8" />
                    GitHub Copilot
                  </div>
                  <p className="text-xs text-textMuted">Name: {cliProviderOutput.name}</p>
                  <p className="text-xs text-textMuted">Auth: {cliProviderOutput.useLoggedInUser ? 'Logged-in user' : 'Token'}</p>
                </div>
              )}
            </div>
          </div>

          {isConfigModalOpen && (
            <ProviderConfigModal
              mode={providerMode}
              initialApiOutput={providerMode === 'api' ? providerOutput : null}
              initialCliOutput={providerMode === 'cli' ? cliProviderOutput : null}
              initialAiFeatures={{
                isAiSummarizationEnabled,
                isCustomerSatisfactionAnalysisEnabled,
                aiSummarizationModelId: selectedAiSummarizationModel,
                customerSatisfactionAnalysisModelId: selectedCustomerSatisfactionAnalysisModel,
              }}
              onSave={providerMode === 'api' ? handleApiProviderSaved : handleCliProviderSaved}
              onCancel={handleCancelConfigModal}
            />
          )}

          {/* Inline backend error */}
          {submitError && (
            <div className="flex items-start gap-2 px-3 py-2 bg-red-500/10 border border-red-500/30 rounded-md">
              <AlertTriangle className="w-4 h-4 text-red-400 shrink-0 mt-0.5" />
              <p className="text-sm text-red-400">{submitError}</p>
            </div>
          )}

          {/* Actions */}
          <div className="pt-2 flex gap-3 border-t border-border">
            {/* Cancel is absent for first-time users (no existing workspaces) */}
            {hasExistingWorkspaces && (
              <button
                type="button"
                onClick={handleCancel}
                disabled={isProcessing}
                className="flex-1 px-4 py-2.5 border border-border rounded-md text-sm font-medium text-text hover:bg-surfaceHighlight transition-colors disabled:opacity-50"
              >
                Cancel
              </button>
            )}
            <button
              type="submit"
              disabled={!isFormValid || isProcessing}
              className="flex-1 px-4 py-2.5 bg-primary hover:bg-primaryHover text-white rounded-md text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex items-center justify-center gap-2 shadow-lg shadow-primary/20 hover:shadow-[0_0_20px_rgba(99,102,241,0.2)]"
            >
              {isProcessing && <Loader2 className="w-4 h-4 animate-spin" />}
              {isProcessing ? 'Creating...' : 'Create Workspace'}
            </button>
          </div>

        </form>
      </div>
    </div>
  );
};

export default CreateWorkspacePage;
