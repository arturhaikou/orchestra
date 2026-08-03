import React from 'react';
import { X, Bot, Wrench, BookOpen } from 'lucide-react';
import { AgentStarterTemplateDto } from '../../types';
import { renderMarkdown } from '../../utils/markdownRenderer';

interface TemplateUsageModalProps {
  isOpen: boolean;
  template: AgentStarterTemplateDto | null;
  onClose: () => void;
  onUseTemplate: (template: AgentStarterTemplateDto) => void;
}

const TemplateUsageModal: React.FC<TemplateUsageModalProps> = ({
  isOpen,
  template,
  onClose,
  onUseTemplate,
}) => {
  if (!isOpen || !template) return null;

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center p-4 bg-black/80 backdrop-blur-sm animate-fade-in">
      <div className="bg-surface border border-border rounded-xl shadow-2xl overflow-hidden animate-scale-in max-w-2xl w-full max-h-[85vh] flex flex-col">
        {/* Header */}
        <div className="px-6 py-4 border-b border-border flex items-center justify-between">
          <h2 className="text-xl font-semibold text-text">{template.name}</h2>
          <button
            onClick={onClose}
            className="p-1 text-textMuted hover:text-text hover:bg-surfaceHighlight rounded-md transition-colors"
            aria-label="Close modal"
          >
            <X className="w-5 h-5" />
          </button>
        </div>

        {/* Content */}
        <div className="flex-1 overflow-y-auto px-6 py-4 space-y-6">
          {/* Description */}
          <section>
            <h3 className="text-sm font-semibold text-text mb-2">About</h3>
            <p className="text-sm text-textMuted leading-relaxed">{template.description}</p>
          </section>

          {/* Capabilities */}
          <section>
            <h3 className="text-sm font-semibold text-text mb-2">Capabilities</h3>
            <div className="flex flex-wrap gap-2">
              {template.capabilities.map(cap => (
                <span
                  key={cap}
                  className="text-xs px-3 py-1 rounded-full bg-primary/10 text-primary border border-primary/20"
                >
                  {cap}
                </span>
              ))}
            </div>
          </section>

          {/* Recommended Setup */}
          <section>
            <h3 className="text-sm font-semibold text-text mb-3">Recommended Setup</h3>
            <div className="space-y-3">
              {/* Sub-Agents */}
              {template.suggestedSubAgentDescriptions.length > 0 && (
                <div>
                  <div className="flex items-center gap-2 mb-2">
                    <Bot className="w-4 h-4 text-amber-400" />
                    <span className="text-xs font-medium text-textMuted">Sub-Agents</span>
                  </div>
                  <div className="flex flex-wrap gap-2 ml-6">
                    {template.suggestedSubAgentDescriptions.map(desc => (
                      <span
                        key={desc}
                        className="text-xs px-2 py-1 rounded-md bg-amber-500/10 border border-amber-500/20 text-amber-300"
                      >
                        {desc}
                      </span>
                    ))}
                  </div>
                </div>
              )}

              {/* Tools */}
              {template.suggestedToolLabels.length > 0 && (
                <div>
                  <div className="flex items-center gap-2 mb-2">
                    <Wrench className="w-4 h-4 text-amber-400" />
                    <span className="text-xs font-medium text-textMuted">Tools</span>
                  </div>
                  <div className="flex flex-wrap gap-2 ml-6">
                    {template.suggestedToolLabels.map(label => (
                      <span
                        key={label}
                        className="text-xs px-2 py-1 rounded-md bg-amber-500/10 border border-amber-500/20 text-amber-300"
                      >
                        {label}
                      </span>
                    ))}
                  </div>
                </div>
              )}

              {/* Skills */}
              {template.suggestedSkillDescriptions.length > 0 && (
                <div>
                  <div className="flex items-center gap-2 mb-2">
                    <BookOpen className="w-4 h-4 text-amber-400" />
                    <span className="text-xs font-medium text-textMuted">Skills</span>
                  </div>
                  <div className="flex flex-wrap gap-2 ml-6">
                    {template.suggestedSkillDescriptions.map(skill => (
                      <span
                        key={skill}
                        className="text-xs px-2 py-1 rounded-md bg-amber-500/10 border border-amber-500/20 text-amber-300"
                      >
                        {skill}
                      </span>
                    ))}
                  </div>
                </div>
              )}
            </div>
          </section>

          {/* Usage Guide / Examples */}
          <section>
            <h3 className="text-sm font-semibold text-text mb-2">How to Use</h3>
            <div className="text-sm text-textMuted leading-relaxed bg-surfaceHighlight p-4 rounded-lg border border-border max-h-64 overflow-y-auto prose prose-invert max-w-none">
              <div
                dangerouslySetInnerHTML={{ __html: renderMarkdown(template.usageGuide) }}
                className="prose prose-sm prose-invert max-w-none space-y-2"
              />
            </div>
          </section>
        </div>

        {/* Footer */}
        <div className="px-6 py-4 border-t border-border flex items-center gap-3">
          <button
            onClick={onClose}
            className="px-4 py-2 text-sm font-medium text-textMuted hover:text-text hover:bg-surfaceHighlight rounded-md transition-colors"
          >
            Close
          </button>
          <button
            onClick={() => {
              onUseTemplate(template);
              onClose();
            }}
            className="flex-1 bg-primary hover:bg-primaryHover text-white px-4 py-2 rounded-md text-sm font-medium transition-colors"
          >
            Use Template
          </button>
        </div>
      </div>
    </div>
  );
};

export default TemplateUsageModal;
