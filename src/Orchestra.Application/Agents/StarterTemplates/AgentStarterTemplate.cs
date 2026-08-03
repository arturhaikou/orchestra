namespace Orchestra.Application.Agents.StarterTemplates;

public record PredefinedTool(
    string ToolName,
    string? Category = null
);

public record AgentStarterTemplate(
    string Id,
    string Name,
    string Role,
    string Description,
    IReadOnlyList<string> Capabilities,
    string CustomInstructions,
    string UsageGuide,
    bool IsCliAgent,
    IReadOnlyList<string> SuggestedToolLabels,
    IReadOnlyList<string> SuggestedSubAgentDescriptions,
    IReadOnlyList<string> SuggestedSkillDescriptions,
    IReadOnlyList<PredefinedTool> PredefinedTools
);
