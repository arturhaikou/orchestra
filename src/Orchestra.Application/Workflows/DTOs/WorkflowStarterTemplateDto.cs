namespace Orchestra.Application.Workflows.DTOs;

public record WorkflowStarterTemplateStepDto(
    int Order,
    string Label,
    string Description,
    string AgentRequirementType,
    string AgentRequirementId,
    string AgentRequirementName,
    bool PassPreviousOutput
);

public record WorkflowStarterTemplateDto(
    string Id,
    string Name,
    string Description,
    string UsageGuide,
    IReadOnlyList<WorkflowStarterTemplateStepDto> Steps
);
