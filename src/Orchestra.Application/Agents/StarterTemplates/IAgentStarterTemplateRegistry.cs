namespace Orchestra.Application.Agents.StarterTemplates;

public interface IAgentStarterTemplateRegistry
{
    IReadOnlyList<AgentStarterTemplate> GetAll();
}
