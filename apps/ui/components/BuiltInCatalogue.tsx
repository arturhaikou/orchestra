import React, { useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { ArrowLeft } from 'lucide-react';
import { getAgentTemplates } from '../services/agentService';
import { AgentTemplateDto } from '../types';
import TemplateCard from './TemplateCard';
import CatalogueSkeleton from './CatalogueSkeleton';
import CatalogueEmptyState from './CatalogueEmptyState';

interface BuiltInCatalogueProps {
  workspaceId: string;
  onViewAgent: (agentId: string) => void;
  onBack: () => void;
  onAgentDeployed?: () => void;
}

const BuiltInCatalogue: React.FC<BuiltInCatalogueProps> = ({
  workspaceId,
  onViewAgent,
  onBack,
}) => {
  const navigate = useNavigate();
  const [templates, setTemplates] = useState<AgentTemplateDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const fetchTemplates = async () => {
    setLoading(true);
    setError(null);
    try {
      const data = await getAgentTemplates(workspaceId);
      setTemplates(data);
    } catch {
      setError('Failed to load templates. Please try again.');
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    fetchTemplates();
  }, [workspaceId]);

  const handleDeployClick = (templateId: string) => {
    navigate(`/workspaces/${workspaceId}/agents/deploy/${templateId}`);
  };

  if (loading) return <CatalogueSkeleton />;

  if (error) {
    return (
      <div className="flex flex-col items-center justify-center p-12 text-center">
        <p className="text-sm text-red-400 mb-4">{error}</p>
        <div className="flex gap-4">
          <button
            onClick={fetchTemplates}
            className="text-sm text-primary hover:underline"
          >
            Retry
          </button>
          <button
            onClick={onBack}
            className="text-sm text-textMuted hover:text-text hover:underline transition-colors flex items-center"
          >
            <ArrowLeft className="w-4 h-4 mr-2" />
            Back to Agents
          </button>
        </div>
      </div>
    );
  }

  if (templates.length === 0) {
    return <CatalogueEmptyState onBack={onBack} />;
  }

  return (
    <div>
      <button
        onClick={onBack}
        className="flex items-center text-sm text-textMuted hover:text-text mb-6 transition-colors"
      >
        <ArrowLeft className="w-4 h-4 mr-2" />
        Back to Agents
      </button>
      <div className="mb-6">
        <h2 className="text-2xl font-bold text-text">Deploy Built-In Agent</h2>
        <p className="text-sm text-textMuted mt-1">
          Choose a pre-configured agent template to deploy to your workspace.
        </p>
      </div>
      <div className="grid grid-cols-1 sm:grid-cols-2 lg:grid-cols-3 xl:grid-cols-4 gap-6">
        {templates.map((template) => (
          <TemplateCard
            key={template.templateId}
            template={template}
            onDeploy={handleDeployClick}
            onViewAgent={onViewAgent}
          />
        ))}
      </div>
    </div>
  );
};

export default BuiltInCatalogue;
