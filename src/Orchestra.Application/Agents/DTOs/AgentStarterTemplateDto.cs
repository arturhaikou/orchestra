namespace Orchestra.Application.Agents.DTOs;

public record PredefinedToolDto(
    string ToolName,
    string? Category = null
);

public record AgentStarterTemplateDto(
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
    IReadOnlyList<PredefinedToolDto> PredefinedTools
);
