import React, { useEffect, useRef, useState } from 'react';
import { X, Loader2, AlertTriangle, Cloud, Server } from 'lucide-react';
import { SiGithubcopilot } from '@icons-pack/react-simple-icons';
import ProviderCardSelector, { ProviderCardSelectorOutput } from './ProviderCardSelector';
import CliProviderConfigForm, { CliProviderConfigOutput } from './cli/CliProviderConfigForm';
import ToggleSwitch from './ToggleSwitch';
import ModelSelector from './ModelSelector';

// Re-export so consumers can import the result types from this module.
export type { ProviderCardSelectorOutput };

export interface ApiProviderModalResult extends ProviderCardSelectorOutput {
  isAiSummarizationEnabled: boolean;
  isCustomerSatisfactionAnalysisEnabled: boolean;
  aiSummarizationModelId?: string;
  customerSatisfactionAnalysisModelId?: string;
}

export interface CliProviderModalResult extends CliProviderConfigOutput {}

interface ProviderConfigModalProps {
  mode: 'api' | 'cli';
  initialApiOutput?: ProviderCardSelectorOutput | null;
  initialCliOutput?: CliProviderConfigOutput | null;
  initialAiFeatures?: {
    isAiSummarizationEnabled: boolean;
    isCustomerSatisfactionAnalysisEnabled: boolean;
    aiSummarizationModelId?: string;
    customerSatisfactionAnalysisModelId?: string;
  };
  onSave: (result: ApiProviderModalResult | CliProviderModalResult) => void;
  onCancel: () => void;
  isSaving?: boolean;
}

const ProviderConfigModal: React.FC<ProviderConfigModalProps> = ({
  mode,
  initialApiOutput,
  initialCliOutput,
  initialAiFeatures,
  onSave,
  onCancel,
  isSaving = false,
}) => {
  const isApi = mode === 'api';
  const dialogRef = useRef<HTMLDivElement>(null);

  const [providerOutput, setProviderOutput] = useState<ProviderCardSelectorOutput | null>(
    initialApiOutput ?? null
  );
  const [cliOutput, setCliOutput] = useState<CliProviderConfigOutput | null>(
    initialCliOutput ?? null
  );

  const [isAiSummarizationEnabled, setIsAiSummarizationEnabled] = useState(
    initialAiFeatures?.isAiSummarizationEnabled ?? false
  );
  const [isCustomerSatisfactionAnalysisEnabled, setIsCustomerSatisfactionAnalysisEnabled] =
    useState(initialAiFeatures?.isCustomerSatisfactionAnalysisEnabled ?? false);
  const [aiSummarizationModelId, setAiSummarizationModelId] = useState<string | undefined>(
    initialAiFeatures?.aiSummarizationModelId
  );
  const [customerSatisfactionAnalysisModelId, setCustomerSatisfactionAnalysisModelId] =
    useState<string | undefined>(initialAiFeatures?.customerSatisfactionAnalysisModelId);

  const availableModels = providerOutput?.availableModels ?? [];

  useEffect(() => {
    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Escape') onCancel();
    };
    document.addEventListener('keydown', handleKeyDown);
    return () => document.removeEventListener('keydown', handleKeyDown);
  }, [onCancel]);

  const canSave = isApi
    ? providerOutput !== null && providerOutput.isValid
    : cliOutput !== null && cliOutput.isValid;

  const handleSave = () => {
    if (!canSave) return;
    if (isApi && providerOutput) {
      onSave({
        ...providerOutput,
        isAiSummarizationEnabled,
        isCustomerSatisfactionAnalysisEnabled,
        aiSummarizationModelId,
        customerSatisfactionAnalysisModelId,
      });
    } else if (!isApi && cliOutput) {
      onSave(cliOutput);
    }
  };

  const handleProviderChange = (output: ProviderCardSelectorOutput | null) => {
    setProviderOutput(output);
    if (!output?.isValid) {
      setAiSummarizationModelId(undefined);
      setCustomerSatisfactionAnalysisModelId(undefined);
    }
  };

  return (
    <div className="fixed inset-0 z-[60] flex items-center justify-center p-4 bg-black/80 backdrop-blur-sm">
      <div
        ref={dialogRef}
        className="bg-surface border border-border w-full max-w-2xl rounded-xl shadow-2xl overflow-hidden flex flex-col max-h-[90vh]"
      >
        <div className="px-6 py-4 border-b border-border flex justify-between items-center bg-surfaceHighlight/50 shrink-0">
          <div>
            <h3 className="text-base font-semibold text-text">
              {isApi ? 'Configure API Provider' : 'Configure CLI Provider'}
            </h3>
            <p className="text-xs text-textMuted mt-0.5">
              {isApi
                ? 'Select and validate your API provider.'
                : 'Configure your GitHub Copilot CLI connection.'}
            </p>
          </div>
          <button
            onClick={onCancel}
            disabled={isSaving}
            className="p-1 hover:bg-surfaceHighlight rounded-full text-textMuted hover:text-text transition-colors disabled:opacity-50"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        <div className="p-6 overflow-y-auto space-y-6">
          {isApi ? (
            <>
              <ProviderCardSelector
                onChange={handleProviderChange}
                initialProviderType={initialApiOutput?.providerType}
              />

              {providerOutput?.isValid && (
                <div className="space-y-4 border-t border-border pt-4">
                  <h4 className="text-[10px] font-bold text-textMuted uppercase tracking-widest">
                    AI Features
                  </h4>

                  <ToggleSwitch
                    id="aiSummarizationModal"
                    checked={isAiSummarizationEnabled}
                    onChange={checked => {
                      setIsAiSummarizationEnabled(checked);
                      if (!checked) setAiSummarizationModelId(undefined);
                    }}
                    label="Enable AI Summarization"
                  />
                  {isAiSummarizationEnabled && availableModels.length > 0 && (
                    <div className="ml-4">
                      <ModelSelector
                        label="Model for AI Summarization"
                        selectedModel={aiSummarizationModelId}
                        availableModels={availableModels}
                        onModelChange={setAiSummarizationModelId}
                        isLoading={false}
                        error={null}
                      />
                    </div>
                  )}

                  <ToggleSwitch
                    id="customerSatisfactionModal"
                    checked={isCustomerSatisfactionAnalysisEnabled}
                    onChange={checked => {
                      setIsCustomerSatisfactionAnalysisEnabled(checked);
                      if (!checked) setCustomerSatisfactionAnalysisModelId(undefined);
                    }}
                    label="Enable Customer Satisfaction Analysis"
                  />
                  {isCustomerSatisfactionAnalysisEnabled && availableModels.length > 0 && (
                    <div className="ml-4">
                      <ModelSelector
                        label="Model for Customer Satisfaction Analysis"
                        selectedModel={customerSatisfactionAnalysisModelId}
                        availableModels={availableModels}
                        onModelChange={setCustomerSatisfactionAnalysisModelId}
                        isLoading={false}
                        error={null}
                      />
                    </div>
                  )}
                </div>
              )}
            </>
          ) : (
            <CliProviderConfigForm onChange={setCliOutput} />
          )}
        </div>

        <div className="px-6 py-4 border-t border-border flex justify-end gap-3 shrink-0">
          <button
            type="button"
            onClick={onCancel}
            disabled={isSaving}
            className="px-4 py-2 text-sm text-textMuted hover:text-text border border-border rounded-lg hover:bg-surfaceHighlight transition-colors disabled:opacity-50"
          >
            Cancel
          </button>
          <button
            type="button"
            onClick={handleSave}
            disabled={!canSave || isSaving}
            className="flex items-center gap-2 px-4 py-2 text-sm bg-primary text-white rounded-lg hover:bg-primaryHover transition-colors disabled:opacity-50"
          >
            {isSaving && <Loader2 className="w-3.5 h-3.5 animate-spin" />}
            {isSaving ? 'Saving…' : 'Save Provider'}
          </button>
        </div>
      </div>
    </div>
  );
};

export default ProviderConfigModal;
