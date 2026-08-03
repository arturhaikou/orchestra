import React, { useEffect, useState } from 'react';
import { useParams, useNavigate } from 'react-router-dom';
import { ChevronLeft } from 'lucide-react';
import { AgentStarterTemplateDto, WorkflowStarterTemplateDto, PendingWorkflowTemplate } from '../../types';
import { getStarterTemplates } from '../../services/agentService';
import { getWorkflowStarterTemplates } from '../../services/workflowService';
import StarterTemplateCard from '../agents/StarterTemplateCard';
import TemplateUsageModal from '../agents/TemplateUsageModal';
import { WorkflowTemplateCard } from '../workflows/WorkflowTemplateCard';
import { WorkflowTemplateUsageModal } from '../workflows/WorkflowTemplateUsageModal';
import CatalogueSkeleton from '../CatalogueSkeleton';
import CatalogueEmptyState from '../CatalogueEmptyState';

type TemplateTab = 'agents' | 'workflows';

const TemplatesPage: React.FC = () => {
  const { workspaceId } = useParams<{ workspaceId: string }>();
  const navigate = useNavigate();

  const [templates, setTemplates] = useState<AgentStarterTemplateDto[]>([]);
  const [workflowTemplates, setWorkflowTemplates] = useState<WorkflowStarterTemplateDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [selectedTemplate, setSelectedTemplate] = useState<AgentStarterTemplateDto | null>(null);
  const [selectedWorkflowTemplate, setSelectedWorkflowTemplate] = useState<WorkflowStarterTemplateDto | null>(null);
  const [activeTab, setActiveTab] = useState<TemplateTab>('agents');

  useEffect(() => {
    const loadTemplates = async () => {
      try {
        setLoading(true);
        const [agentData, workflowData] = await Promise.all([
          getStarterTemplates(),
          getWorkflowStarterTemplates()
        ]);
        setTemplates(agentData);
        setWorkflowTemplates(workflowData);
      } catch (err) {
        setError(err instanceof Error ? err.message : 'Failed to load templates');
      } finally {
        setLoading(false);
      }
    };

    loadTemplates();
  }, []);

  const handleUseTemplate = (template: AgentStarterTemplateDto) => {
    if (!workspaceId) return;

    if (template.isCliAgent) {
      navigate(`/workspaces/${workspaceId}/agents/new-cli`, {
        state: { starterTemplate: template },
      });
    } else {
      navigate(`/workspaces/${workspaceId}/agents/new`, {
        state: { starterTemplate: template },
      });
    }
  };

  const handleWorkflowTemplateSuccess = (pendingTemplate: PendingWorkflowTemplate) => {
    if (!workspaceId) return;
    navigate(`/workspaces/${workspaceId}/workflows`, {
      state: { pendingWorkflowTemplate: pendingTemplate }
    });
  };

  const displayTemplates = activeTab === 'agents' ? templates : workflowTemplates;
  const hasTemplates = templates.length > 0 || workflowTemplates.length > 0;

  return (
    <div className="max-w-7xl mx-auto py-8 px-4">
      {/* Header */}
      <div className="mb-8">
        <div className="flex items-center gap-2 mb-4">
          <button
            onClick={() => navigate(-1)}
            className="p-1.5 hover:bg-surfaceHighlight rounded-lg transition-colors"
            aria-label="Go back"
          >
            <ChevronLeft className="w-5 h-5 text-textMuted hover:text-text" />
          </button>
        </div>
        <h1 className="text-3xl font-bold text-text">Templates</h1>
        <p className="text-sm text-textMuted mt-2">
          Pre-built blueprints — fully customizable starting points
        </p>
      </div>

      {/* Loading state */}
      {loading && <CatalogueSkeleton />}

      {/* Error state */}
      {error && !loading && (
        <div className="bg-red-500/10 border border-red-500/20 rounded-lg p-4 text-red-400 text-sm">
          {error}
        </div>
      )}

      {/* Empty state */}
      {!loading && !error && !hasTemplates && (
        <CatalogueEmptyState onBack={() => navigate(-1)} />
      )}

      {/* Toggle Tabs */}
      {!loading && !error && hasTemplates && (
        <>
          <div className="mb-6 flex gap-2">
            <button
              onClick={() => setActiveTab('agents')}
              className={`px-4 py-2 rounded-lg font-medium text-sm transition-colors ${
                activeTab === 'agents'
                  ? 'bg-primary text-white'
                  : 'bg-surfaceHighlight text-text hover:bg-surfaceHighlight/80'
              }`}
            >
              Agent Templates {templates.length > 0 && `(${templates.length})`}
            </button>
            <button
              onClick={() => setActiveTab('workflows')}
              className={`px-4 py-2 rounded-lg font-medium text-sm transition-colors ${
                activeTab === 'workflows'
                  ? 'bg-primary text-white'
                  : 'bg-surfaceHighlight text-text hover:bg-surfaceHighlight/80'
              }`}
            >
              Workflow Templates {workflowTemplates.length > 0 && `(${workflowTemplates.length})`}
            </button>
          </div>

          {/* Templates Grid */}
          {displayTemplates.length > 0 ? (
            <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 gap-6">
              {activeTab === 'agents' &&
                templates.map(template => (
                  <StarterTemplateCard
                    key={template.id}
                    template={template}
                    onUseTemplate={handleUseTemplate}
                    onShowUsage={setSelectedTemplate}
                  />
                ))}
              {activeTab === 'workflows' &&
                workflowTemplates.map(template => (
                  <WorkflowTemplateCard
                    key={template.id}
                    template={template}
                    onUseTemplate={() => setSelectedWorkflowTemplate(template)}
                    onShowUsage={() => setSelectedWorkflowTemplate(template)}
                  />
                ))}
            </div>
          ) : (
            <div className="text-center py-12">
              <p className="text-textMuted">No {activeTab} templates available.</p>
            </div>
          )}
        </>
      )}

      {/* Agent Template Usage Modal */}
      <TemplateUsageModal
        isOpen={selectedTemplate !== null}
        template={selectedTemplate}
        onClose={() => setSelectedTemplate(null)}
        onUseTemplate={handleUseTemplate}
      />

      {/* Workflow Template Usage Modal */}
      {workspaceId && (
        <WorkflowTemplateUsageModal
          isOpen={selectedWorkflowTemplate !== null}
          template={selectedWorkflowTemplate}
          workspaceId={workspaceId}
          onClose={() => setSelectedWorkflowTemplate(null)}
          onSuccess={handleWorkflowTemplateSuccess}
        />
      )}
    </div>
  );
};

export default TemplatesPage;
