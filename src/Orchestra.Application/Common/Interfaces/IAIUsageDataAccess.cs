using Orchestra.Domain.Entities;

namespace Orchestra.Application.Common.Interfaces;

public interface IAIUsageDataAccess
{
    Task<Guid> CreateAsync(AIUsageRecord record, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AIUsageRecord>> GetByDateRangeAsync(DateTime from, DateTime to, Guid? workspaceId = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AIUsageRecord>> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken = default);
    Task<AIUsageSummary> GetSummaryAsync(DateTime from, DateTime to, Guid? workspaceId = null, CancellationToken cancellationToken = default);
}

public record AIUsageSummary(
    decimal TotalEstimatedCostUsd,
    double TotalNanoAiu,
    long TotalInputTokens,
    long TotalOutputTokens,
    int TotalRecords);
