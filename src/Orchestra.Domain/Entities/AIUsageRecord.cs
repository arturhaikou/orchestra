using Orchestra.Domain.Enums;

namespace Orchestra.Domain.Entities;

public class AIUsageRecord
{
    public Guid Id { get; private set; }
    public Guid? JobId { get; private set; }
    public Guid? AgentId { get; private set; }
    public Guid? WorkspaceId { get; private set; }
    public string Model { get; private set; } = string.Empty;
    public AIUsageProvider Provider { get; private set; }
    public long? InputTokens { get; private set; }
    public long? OutputTokens { get; private set; }
    public long? ReasoningTokens { get; private set; }
    public long? CacheReadTokens { get; private set; }
    public long? CacheWriteTokens { get; private set; }
    public double? NanoAiu { get; private set; }
    public decimal? EstimatedCostUsd { get; private set; }
    public long? ApiCallDurationMs { get; private set; }
    public int? LinesAdded { get; private set; }
    public int? LinesRemoved { get; private set; }
    public string? FilesModified { get; private set; }
    public string? Initiator { get; private set; }
    public DateTime CreatedAt { get; private set; }

    private AIUsageRecord() { }

    public static AIUsageRecord Create(
        string model,
        AIUsageProvider provider,
        Guid? jobId = null,
        Guid? agentId = null,
        Guid? workspaceId = null,
        long? inputTokens = null,
        long? outputTokens = null,
        long? reasoningTokens = null,
        long? cacheReadTokens = null,
        long? cacheWriteTokens = null,
        double? nanoAiu = null,
        decimal? estimatedCostUsd = null,
        long? apiCallDurationMs = null,
        int? linesAdded = null,
        int? linesRemoved = null,
        string? filesModified = null,
        string? initiator = null)
    {
        return new AIUsageRecord
        {
            Id = Guid.NewGuid(),
            JobId = jobId,
            AgentId = agentId,
            WorkspaceId = workspaceId,
            Model = model,
            Provider = provider,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            ReasoningTokens = reasoningTokens,
            CacheReadTokens = cacheReadTokens,
            CacheWriteTokens = cacheWriteTokens,
            NanoAiu = nanoAiu,
            EstimatedCostUsd = estimatedCostUsd,
            ApiCallDurationMs = apiCallDurationMs,
            LinesAdded = linesAdded,
            LinesRemoved = linesRemoved,
            FilesModified = filesModified,
            Initiator = initiator,
            CreatedAt = DateTime.UtcNow
        };
    }
}
