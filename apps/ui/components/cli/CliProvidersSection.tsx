import React, { useState, useRef, useCallback } from 'react';
import { Plus, X, AlertTriangle, Loader2, RefreshCw, Terminal } from 'lucide-react';
import { AiCliIntegration, AiCliProviderType } from '../../types';
import { useCliIntegrations } from '../../hooks/useCliIntegrations';
import { createCliIntegration, updateCliIntegration } from '../../services/cliIntegrationService';
import CliIntegrationCard from './CliIntegrationCard';
import CliProviderConfigForm, { CliProviderConfigOutput } from './CliProviderConfigForm';
import Toast from '../Toast';

interface CliProvidersSectionProps {
  workspaceId: string;
}

const CliProvidersSection: React.FC<CliProvidersSectionProps> = ({ workspaceId }) => {
  const { integrations, isLoading, hasError, retry, deleteIntegration } = useCliIntegrations(workspaceId);

  const [isModalOpen, setIsModalOpen] = useState(false);
  const [editingIntegration, setEditingIntegration] = useState<AiCliIntegration | null>(null);
  const [formOutput, setFormOutput] = useState<CliProviderConfigOutput | null>(null);
  const [isSaving, setIsSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [toast, setToast] = useState<{ message: string; type: 'success' | 'error' } | null>(null);

  // Check if GitHub Copilot provider already exists
  const hasGitHubCopilot = integrations.some(
    (integration) => integration.provider === AiCliProviderType.GITHUB_COPILOT
  );

  const openAddModal = () => {
    setEditingIntegration(null);
    setFormOutput(null);
    setSaveError(null);
    setIsModalOpen(true);
  };

  const openEditModal = (integration: AiCliIntegration) => {
    setEditingIntegration(integration);
    setFormOutput(null);
    setSaveError(null);
    setIsModalOpen(true);
  };

  const closeModal = () => {
    if (isSaving) return;
    setIsModalOpen(false);
    setEditingIntegration(null);
    setFormOutput(null);
    setSaveError(null);
  };

  const handleSave = async () => {
    if (!formOutput?.isValid) return;

    // Prevent adding GitHub Copilot when one already exists (for new additions)
    if (!editingIntegration && hasGitHubCopilot && formOutput.provider === 'GITHUB_COPILOT') {
      setSaveError('GitHub Copilot provider is already configured for this workspace. Only one is allowed per workspace.');
      return;
    }

    setIsSaving(true);
    setSaveError(null);

    try {
      if (editingIntegration) {
        await updateCliIntegration(editingIntegration.id, {
          workspaceId,
          name: formOutput.name.trim(),
          credential: formOutput.useLoggedInUser ? undefined : formOutput.credential.trim(),
          useLoggedInUser: formOutput.useLoggedInUser,
          workingDirectory: formOutput.workingDirectory.trim(),
          cliPath: formOutput.cliPath.trim() || null,
        });
        setToast({ message: `CLI provider '${formOutput.name}' updated.`, type: 'success' });
      } else {
        await createCliIntegration({
          workspaceId,
          name: formOutput.name.trim(),
          provider: AiCliProviderType.GITHUB_COPILOT,
          credential: formOutput.useLoggedInUser ? undefined : formOutput.credential.trim(),
          useLoggedInUser: formOutput.useLoggedInUser,
          workingDirectory: formOutput.workingDirectory.trim(),
          cliPath: formOutput.cliPath.trim() || null,
        });
        setToast({ message: `CLI provider '${formOutput.name}' added.`, type: 'success' });
      }
      setIsModalOpen(false);
      setEditingIntegration(null);
      setFormOutput(null);
      retry();
    } catch (err) {
      setSaveError(err instanceof Error ? err.message : 'Failed to save CLI provider.');
    } finally {
      setIsSaving(false);
    }
  };

  return (
    <div className="space-y-4">
      <div className="flex items-center justify-between">
        <div>
          <h3 className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
            CLI Providers
          </h3>
          <p className="text-xs text-textMuted mt-0.5">
            Manage AI CLI connections for this workspace. Only one GitHub Copilot provider per workspace.
          </p>
        </div>
        <button
          type="button"
          onClick={openAddModal}
          disabled={hasGitHubCopilot && !isLoading}
          title={hasGitHubCopilot ? 'GitHub Copilot is already configured for this workspace' : 'Add a new CLI provider'}
          className="flex items-center gap-1.5 px-3 py-1.5 bg-primary text-white rounded-lg text-xs font-medium hover:bg-primaryHover transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
        >
          <Plus className="w-3.5 h-3.5" />
          Add
        </button>
      </div>

      {hasError && (
        <div className="bg-red-500/10 border border-red-500/20 rounded-lg p-3 flex items-center justify-between text-red-400 text-sm">
          <span>Could not load CLI providers.</span>
          <button onClick={retry} className="flex items-center gap-1 hover:text-red-300 transition-colors">
            <RefreshCw size={14} />
            Retry
          </button>
        </div>
      )}

      {isLoading && (
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          {Array.from({ length: 2 }).map((_, i) => (
            <CliCardSkeleton key={i} />
          ))}
        </div>
      )}

      {!isLoading && !hasError && integrations.length === 0 && (
        <EmptyState onAdd={openAddModal} />
      )}

      {!isLoading && !hasError && integrations.length > 0 && (
        <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
          {integrations.map(integration => (
            <CliCardWithDeleteRef
              key={integration.id}
              integration={integration}
              onEdit={() => openEditModal(integration)}
              onDelete={deleteIntegration}
            />
          ))}
        </div>
      )}

      {isModalOpen && (
        <CliProviderModal
          integration={editingIntegration}
          onClose={closeModal}
          onChange={setFormOutput}
          onSave={handleSave}
          isSaving={isSaving}
          saveError={saveError}
          isValid={formOutput?.isValid ?? false}
        />
      )}

      {toast && (
        <Toast message={toast.message} type={toast.type} onClose={() => setToast(null)} />
      )}
    </div>
  );
};

const CliCardSkeleton: React.FC = () => (
  <div className="bg-surface border border-border rounded-[10px] h-[136px] flex flex-col animate-pulse">
    <div className="flex items-start gap-3 px-3.5 pt-3.5 pb-2.5">
      <div className="w-9 h-9 rounded-lg bg-border shrink-0" />
      <div className="flex-1 pt-0.5 space-y-1.5">
        <div className="h-4 bg-border rounded w-3/4" />
        <div className="h-3 bg-border rounded w-1/2" />
      </div>
    </div>
    <div className="flex-1 px-3.5 pb-2.5">
      <div className="h-3 bg-border rounded w-1/3" />
    </div>
    <div className="h-10 bg-border/40 rounded-b-[10px]" />
  </div>
);

const EmptyState: React.FC<{ onAdd: () => void }> = ({ onAdd }) => (
  <div className="flex flex-col items-center justify-center py-10 text-center gap-3 border border-dashed border-border rounded-lg bg-surfaceHighlight/20">
    <div className="w-10 h-10 rounded-xl bg-surfaceHighlight border border-border flex items-center justify-center">
      <Terminal className="w-5 h-5 text-textMuted" />
    </div>
    <div>
      <h3 className="text-sm font-semibold text-text">No CLI providers yet</h3>
      <p className="text-xs text-textMuted mt-0.5">Add a GitHub Copilot CLI connection to enable CLI-based agent execution.</p>
    </div>
    <button
      onClick={onAdd}
      className="flex items-center gap-1.5 px-3 py-1.5 bg-primary text-white rounded-lg text-xs font-medium hover:bg-primaryHover transition-colors"
    >
      <Plus className="w-3.5 h-3.5" />
      Add CLI Provider
    </button>
  </div>
);

interface CliCardWithDeleteRefProps {
  integration: AiCliIntegration;
  onEdit: () => void;
  onDelete: (id: string) => Promise<void>;
}

const CliCardWithDeleteRef: React.FC<CliCardWithDeleteRefProps> = ({ integration, onEdit, onDelete }) => {
  const deleteBtnRef = useRef<HTMLButtonElement>(null);
  return (
    <CliIntegrationCard
      integration={integration}
      onEdit={onEdit}
      onDelete={() => onDelete(integration.id)}
      deleteButtonRef={deleteBtnRef}
    />
  );
};

interface CliProviderModalProps {
  integration: AiCliIntegration | null;
  onClose: () => void;
  onChange: (output: CliProviderConfigOutput | null) => void;
  onSave: () => void;
  isSaving: boolean;
  saveError: string | null;
  isValid: boolean;
}

const CliProviderModal: React.FC<CliProviderModalProps> = ({
  integration,
  onClose,
  onChange,
  onSave,
  isSaving,
  saveError,
  isValid,
}) => (
  <div className="fixed inset-0 z-[60] flex items-center justify-center p-4 bg-black/80 backdrop-blur-sm">
    <div className="bg-surface border border-border w-full max-w-xl rounded-xl shadow-2xl overflow-hidden flex flex-col max-h-[90vh]">
      <div className="px-6 py-4 border-b border-border flex justify-between items-center bg-surfaceHighlight/50 shrink-0">
        <div>
          <h3 className="text-base font-semibold text-text">
            {integration ? 'Edit CLI Provider' : 'Add CLI Provider'}
          </h3>
          <p className="text-xs text-textMuted mt-0.5">Configure a GitHub Copilot CLI connection.</p>
        </div>
        <button
          onClick={onClose}
          disabled={isSaving}
          className="p-1 hover:bg-surfaceHighlight rounded-full text-textMuted hover:text-text transition-colors disabled:opacity-50"
        >
          <X className="w-5 h-5" />
        </button>
      </div>

      <div className="p-6 overflow-y-auto">
        <CliProviderConfigForm
          onChange={onChange}
          isEditMode={!!integration}
          initialName={integration?.name ?? ''}
          initialUseLoggedInUser={integration?.useLoggedInUser ?? false}
          initialCredential=""
          initialWorkingDirectory={integration?.workingDirectory ?? ''}
          initialCliPath={integration?.cliPath ?? ''}
        />

        {saveError && (
          <div className="mt-4 flex items-start gap-2 p-3 bg-red-500/10 border border-red-500/20 rounded-lg text-red-400 text-sm">
            <AlertTriangle size={14} className="shrink-0 mt-0.5" />
            {saveError}
          </div>
        )}
      </div>

      <div className="px-6 py-4 border-t border-border flex justify-end gap-3 shrink-0">
        <button
          type="button"
          onClick={onClose}
          disabled={isSaving}
          className="px-4 py-2 text-sm text-textMuted hover:text-text border border-border rounded-lg hover:bg-surfaceHighlight transition-colors disabled:opacity-50"
        >
          Cancel
        </button>
        <button
          type="button"
          onClick={onSave}
          disabled={isSaving || !isValid}
          className="flex items-center gap-2 px-4 py-2 text-sm bg-primary text-white rounded-lg hover:bg-primaryHover transition-colors disabled:opacity-50"
        >
          {isSaving && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
          {isSaving ? 'Saving…' : 'Save Provider'}
        </button>
      </div>
    </div>
  </div>
);

export default CliProvidersSection;
