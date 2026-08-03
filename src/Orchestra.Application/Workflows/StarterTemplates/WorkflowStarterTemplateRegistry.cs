namespace Orchestra.Application.Workflows.StarterTemplates;

public class WorkflowStarterTemplateRegistry : IWorkflowStarterTemplateRegistry
{
    private readonly List<WorkflowStarterTemplate> _templates;

    public WorkflowStarterTemplateRegistry()
    {
        _templates = new List<WorkflowStarterTemplate>
        {
            CreatePlanCodePipelineTemplate()
        };
    }

    public IReadOnlyList<WorkflowStarterTemplate> GetAll()
    {
        return _templates.AsReadOnly();
    }

    private static WorkflowStarterTemplate CreatePlanCodePipelineTemplate()
    {
        return new WorkflowStarterTemplate(
            Id: "plan-code-pipeline",
            Name: "Plan → Code Pipeline",
            Description: "A two-step workflow that combines planning and coding. First, the Planning Agent analyzes requirements and creates a plan. Then, the Coding Agent implements the solution based on the plan.",
            UsageGuide: "Use this template to create structured development workflows where planning precedes implementation. Perfect for feature development, refactoring, and complex bug fixes.",
            Steps: new[]
            {
                new WorkflowStarterTemplateStep(
                    Order: 1,
                    Label: "Planning Agent",
                    Description: "Analyzes requirements and creates a detailed implementation plan",
                    AgentRequirementType: "StarterTemplate",
                    AgentRequirementId: "dev-planning-agent",
                    AgentRequirementName: "Planning Agent",
                    PassPreviousOutput: false
                ),
                new WorkflowStarterTemplateStep(
                    Order: 2,
                    Label: "Coding Agent",
                    Description: "Implements the solution based on the plan from the previous step",
                    AgentRequirementType: "BuiltIn",
                    AgentRequirementId: "coding",
                    AgentRequirementName: "Coding Agent",
                    PassPreviousOutput: true
                )
            }
        );
    }
}
