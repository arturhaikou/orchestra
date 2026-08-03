import { useState, useEffect } from 'react';
import { X, AlertCircle, CheckCircle, AlertTriangle, Loader2 } from 'lucide-react';
import { WorkflowStarterTemplateDto, Agent, AgentTemplateDto, PendingWorkflowTemplate } from '../../types';
import { getAgents } from '../../services/agentService';
import { getAgentTemplates } from '../../services/agentService';
import { createAgent } from '../../services/agentService';
import { createAgentFromTemplate } from '../../services/agentService';
import { getStarterTemplates } from '../../services/agentService';

interface WorkflowTemplateUsageModalProps {
  isOpen: boolean;
  template: WorkflowStarterTemplateDto | null;
  workspaceId: string;
  onClose: () => void;
  onSuccess: (pendingTemplate: PendingWorkflowTemplate) => void;
}

type StepStatus = 'exists' | 'will-create' | 'blocked';

interface StepStatusInfo {
  status: StepStatus;
  label: string;
  reason?: string;
}

export const WorkflowTemplateUsageModal = ({
  isOpen,
  template,
  workspaceId,
  onClose,
  onSuccess
}: WorkflowTemplateUsageModalProps) => {
  const [stepStatuses, setStepStatuses] = useState<StepStatusInfo[]>([]);
  const [loading, setLoading] = useState(false);
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const loadStatusInfo = async () => {
    if (!template) return;
    try {
      setLoading(true);
      setError(null);

      const [agents, agentTemplates, starterTemplates] = await Promise.all([
        getAgents(workspaceId),
        getAgentTemplates(workspaceId),
        getStarterTemplates()
      ]);

      const statuses: StepStatusInfo[] = template.steps.map(step => {
        if (step.agentRequirementType === 'StarterTemplate') {
          const exists = agents.some(
            a => a.role?.toLowerCase().includes('planning') ||
                 a.name?.toLowerCase().includes('planning') ||
                 a.name === 'Planning Agent'
          );
          return {
            status: exists ? 'exists' : 'will-create',
            label: step.label,
            reason: undefined
          };
        } else {
          const builtInTemplate = agentTemplates.find(t => t.templateId === step.agentRequirementId);

          if (!builtInTemplate) {
            return {
              status: 'blocked',
              label: step.label,
              reason: 'Template not found'
            };
          }

          const availability = builtInTemplate.availability;
          if (availability.status === 'ALREADY_DEPLOYED') {
            return {
              status: 'exists',
              label: step.label,
              reason: undefined
            };
          } else if (availability.status === 'AVAILABLE') {
            return {
              status: 'will-create',
              label: step.label,
              reason: undefined
            };
          } else {
            return {
              status: 'blocked',
              label: step.label,
              reason: availability.reason || 'Prerequisites not met'
            };
          }
        }
      });

      setStepStatuses(statuses);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to check availability');
      setStepStatuses([]);
    } finally {
      setLoading(false);
    }
  };

  // Auto-load status when modal opens
  useEffect(() => {
    if (isOpen && template && stepStatuses.length === 0) {
      loadStatusInfo();
    }
  }, [isOpen, template]);

  const handleConfirm = async () => {
    if (!template) return;
    if (stepStatuses.some(s => s.status === 'blocked')) return;

    try {
      setCreating(true);
      setError(null);

      // Create missing agents
      const starterTemplates = await getStarterTemplates();
      const planningTemplate = starterTemplates.find(t => t.id === 'dev-planning-agent');

      for (let i = 0; i < template.steps.length; i++) {
        const step = template.steps[i];
        const status = stepStatuses[i];

        if (status.status === 'will-create') {
          if (step.agentRequirementType === 'StarterTemplate' && planningTemplate) {
            // Create Planning Agent
            await createAgent(workspaceId, {
              name: step.agentRequirementName,
              role: planningTemplate.role,
              capabilities: planningTemplate.capabilities,
              toolActionIds: [],
              customInstructions: planningTemplate.customInstructions
            });
          } else if (step.agentRequirementType === 'BuiltIn') {
            // Deploy Coding Agent
            await createAgentFromTemplate({
              workspaceId,
              templateId: step.agentRequirementId,
              projectPrinciples: ''
            });
          }
        }
      }

      // Re-fetch agents to get IDs
      const updatedAgents = await getAgents(workspaceId);

      // Resolve agent IDs for workflow steps
      const resolvedSteps = template.steps.map(step => {
        let agentId = '';
        let agentName = step.agentRequirementName;
        let agentRole = '';

        if (step.agentRequirementType === 'StarterTemplate') {
          const agent = updatedAgents.find(
            a => a.role?.toLowerCase().includes('planning') ||
                 a.name?.toLowerCase().includes('planning') ||
                 a.name === step.agentRequirementName
          );
          if (agent) {
            agentId = agent.id;
            agentName = agent.name;
            agentRole = agent.role;
          }
        } else {
          const agent = updatedAgents.find(a => a.templateId === step.agentRequirementId);
          if (agent) {
            agentId = agent.id;
            agentName = agent.name;
            agentRole = agent.role;
          }
        }

        return {
          agentId,
          agentName,
          agentRole,
          passPreviousOutput: step.passPreviousOutput
        };
      });

      onSuccess({
        name: template.name,
        description: template.description,
        steps: resolvedSteps
      });

      onClose();
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Failed to create agents');
    } finally {
      setCreating(false);
    }
  };

  if (!isOpen || !template) return null;

  const willCreateAgents = stepStatuses.some(s => s.status === 'will-create');
  const isBlocked = stepStatuses.some(s => s.status === 'blocked');

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-black bg-opacity-50">
      <div className="bg-surface border border-border rounded-lg max-w-2xl w-full mx-4 max-h-[90vh] overflow-y-auto">
        {/* Header */}
        <div className="sticky top-0 bg-surface border-b border-border p-5 flex items-center justify-between">
          <div>
            <h2 className="text-lg font-semibold text-text">{template.name}</h2>
            <p className="text-xs text-textMuted mt-1">{template.description}</p>
          </div>
          <button
            onClick={onClose}
            disabled={creating}
            className="text-textMuted hover:text-text disabled:opacity-50 flex-shrink-0 ml-4"
          >
            <X size={20} />
          </button>
        </div>

        {/* Content */}
        <div className="p-5 space-y-5">
          {error && (
            <div className="p-3 bg-red-500/10 border border-red-500/30 rounded-lg text-sm text-red-400 flex gap-3">
              <AlertCircle size={16} className="flex-shrink-0 mt-0.5" />
              <span>{error}</span>
            </div>
          )}

          {/* Usage Guide */}
          <div className="bg-surfaceHighlight rounded-lg p-4 border border-border/50">
            <h3 className="text-sm font-semibold text-text mb-2">Usage Guide</h3>
            <p className="text-xs text-textMuted leading-relaxed">{template.usageGuide}</p>
          </div>

          {/* Steps and Status */}
          <div>
            <h3 className="text-sm font-semibold text-text mb-3">Workflow Steps</h3>
            {loading ? (
              <div className="flex items-center justify-center py-8">
                <Loader2 size={24} className="animate-spin text-primary" />
              </div>
            ) : (
              <div className="space-y-3">
                {stepStatuses.map((stepStatus, idx) => {
                  const step = template.steps[idx];
                  return (
                    <div
                      key={idx}
                      className="bg-surfaceHighlight border border-border/50 rounded-lg p-3 flex items-start gap-3"
                    >
                      <div className="flex-shrink-0 pt-0.5">
                        {stepStatus.status === 'exists' && (
                          <CheckCircle size={18} className="text-emerald-500" />
                        )}
                        {stepStatus.status === 'will-create' && (
                          <AlertTriangle size={18} className="text-yellow-500" />
                        )}
                        {stepStatus.status === 'blocked' && (
                          <AlertCircle size={18} className="text-red-500" />
                        )}
                      </div>
                      <div className="flex-1">
                        <div className="flex items-center gap-2 mb-1">
                          <div className="text-sm font-semibold text-text">{step.label}</div>
                          <span className="text-xs px-2 py-0.5 rounded-full bg-primary/10 text-primary font-medium">
                            {step.agentRequirementType === 'StarterTemplate' ? 'Starter Template' : 'Built-in'}
                          </span>
                        </div>
                        <p className="text-xs text-textMuted mb-2">{step.description}</p>
                        <div className="flex items-center justify-between">
                          <div className="text-xs">
                            {stepStatus.status === 'exists' && (
                              <span className="text-emerald-400">✓ Already in workspace</span>
                            )}
                            {stepStatus.status === 'will-create' && (
                              <span className="text-yellow-400">⚠ Will be created automatically</span>
                            )}
                            {stepStatus.status === 'blocked' && (
                              <span className="text-red-400">✗ {stepStatus.reason}</span>
                            )}
                          </div>
                          {step.passPreviousOutput && (
                            <span className="text-xs px-2 py-0.5 rounded bg-primary/10 text-primary font-medium">
                              Receives previous output
                            </span>
                          )}
                        </div>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}
          </div>

          {/* Alert if agents will be created */}
          {willCreateAgents && !loading && (
            <div className="p-3 bg-yellow-500/10 border border-yellow-500/30 rounded-lg text-sm text-yellow-400 flex gap-3">
              <AlertTriangle size={16} className="flex-shrink-0 mt-0.5" />
              <span>The missing agents will be created automatically with default settings. You can customize them after the workflow is saved.</span>
            </div>
          )}
        </div>

        {/* Footer */}
        <div className="sticky bottom-0 bg-surface border-t border-border p-4 flex gap-2">
          <button
            onClick={onClose}
            disabled={creating}
            className="flex-1 px-4 py-2 bg-surfaceHighlight hover:bg-surfaceHighlight/80 disabled:opacity-50 text-text text-sm font-medium rounded-md transition-colors"
          >
            Cancel
          </button>
          <button
            onClick={() => {
              if (!loading && stepStatuses.length === 0) {
                loadStatusInfo();
              } else {
                handleConfirm();
              }
            }}
            disabled={creating || loading || isBlocked || stepStatuses.length === 0}
            className="flex-1 px-4 py-2 bg-primary hover:bg-primaryHover disabled:opacity-50 text-white text-sm font-medium rounded-md transition-colors flex items-center justify-center gap-2"
          >
            {creating ? (
              <>
                <Loader2 size={16} className="animate-spin" />
                Creating Agents...
              </>
            ) : stepStatuses.length === 0 ? (
              <>
                <Loader2 size={16} className="animate-spin" />
                Checking...
              </>
            ) : (
              'Use Template'
            )}
          </button>
        </div>
      </div>
    </div>
  );
};
