namespace Orchestra.Application.Workflows.StarterTemplates;

public interface IWorkflowStarterTemplateRegistry
{
    IReadOnlyList<WorkflowStarterTemplate> GetAll();
}
