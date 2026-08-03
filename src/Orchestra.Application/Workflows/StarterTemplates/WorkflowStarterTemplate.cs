namespace Orchestra.Application.Workflows.StarterTemplates;

public record WorkflowStarterTemplateStep(
    int Order,
    string Label,
    string Description,
    string AgentRequirementType,
    string AgentRequirementId,
    string AgentRequirementName,
    bool PassPreviousOutput
);

public record WorkflowStarterTemplate(
    string Id,
    string Name,
    string Description,
    string UsageGuide,
    IReadOnlyList<WorkflowStarterTemplateStep> Steps
);
