import React from 'react';
import { Lightbulb } from 'lucide-react';
import { AgentStarterTemplateDto } from '../../types';

interface StarterTemplateCardProps {
  template: AgentStarterTemplateDto;
  onUseTemplate: (template: AgentStarterTemplateDto) => void;
  onShowUsage: (template: AgentStarterTemplateDto) => void;
}

const StarterTemplateCard: React.FC<StarterTemplateCardProps> = ({
  template,
  onUseTemplate,
  onShowUsage,
}) => {
  return (
    <div className="bg-surface border border-border rounded-xl p-5 flex flex-col gap-4 hover:border-primary/40 transition-colors group">
      {/* Header with name and CLI badge */}
      <div className="flex items-start gap-2">
        <div className="flex-1">
          <h3 className="text-sm font-semibold text-text">{template.name}</h3>
        </div>
        {template.isCliAgent && (
          <span className="text-xs px-2 py-0.5 rounded-full bg-violet-500/20 text-violet-400 font-medium shrink-0">
            CLI
          </span>
        )}
      </div>

      {/* Capabilities */}
      <div className="flex flex-wrap gap-2">
        {template.capabilities.map(cap => (
          <span
            key={cap}
            className="text-xs px-2 py-0.5 rounded-full bg-primary/10 text-primary"
          >
            {cap}
          </span>
        ))}
      </div>

      {/* Description */}
      <p className="text-xs text-textMuted line-clamp-3 leading-relaxed">
        {template.description}
      </p>

      {/* Footer with buttons */}
      <div className="flex items-center gap-2 pt-3 border-t border-border">
        <button
          onClick={() => onShowUsage(template)}
          className="flex items-center justify-center w-8 h-8 text-amber-400 hover:text-amber-300 hover:bg-amber-500/10 rounded-md transition-colors"
          aria-label="View usage recommendations"
          title="Usage recommendations"
        >
          <Lightbulb className="w-4 h-4" />
        </button>
        <button
          onClick={() => onUseTemplate(template)}
          className="flex-1 bg-primary hover:bg-primaryHover text-white px-3 py-1.5 rounded-md text-xs font-medium transition-colors"
        >
          Use Template
        </button>
      </div>
    </div>
  );
};

export default StarterTemplateCard;
