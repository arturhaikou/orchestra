namespace Orchestra.Infrastructure.Services;

public sealed class AIUsageContext
{
    public Guid? JobId { get; set; }
    public Guid? AgentId { get; set; }
    public Guid? WorkspaceId { get; set; }
}
