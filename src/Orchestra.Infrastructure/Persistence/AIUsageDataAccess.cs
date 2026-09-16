using Microsoft.EntityFrameworkCore;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Domain.Entities;

namespace Orchestra.Infrastructure.Persistence;

public class AIUsageDataAccess : IAIUsageDataAccess
{
    private readonly IDbContextFactory<AppDbContext> _contextFactory;
    private readonly INotificationService _notificationService;

    public AIUsageDataAccess(IDbContextFactory<AppDbContext> contextFactory, INotificationService notificationService)
    {
        _contextFactory = contextFactory;
        _notificationService = notificationService;
    }

    public async Task<Guid> CreateAsync(AIUsageRecord record, CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        context.AIUsageRecords.Add(record);
        await context.SaveChangesAsync(cancellationToken);
        _ = _notificationService.NotifyAIUsageUpdatedAsync(cancellationToken);
        return record.Id;
    }

    public async Task<IReadOnlyList<AIUsageRecord>> GetByDateRangeAsync(DateTime from, DateTime to, Guid? workspaceId = null, CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.AIUsageRecords
            .AsNoTracking()
            .Where(r => r.CreatedAt >= from && r.CreatedAt <= to)
            .Where(r => workspaceId == null || r.WorkspaceId == workspaceId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AIUsageRecord>> GetByJobIdAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

        var childJobIds = await context.Jobs
            .AsNoTracking()
            .Where(j => j.ParentJobId == jobId)
            .Select(j => j.Id)
            .ToListAsync(cancellationToken);

        var allJobIds = new HashSet<Guid>(childJobIds) { jobId };

        return await context.AIUsageRecords
            .AsNoTracking()
            .Where(r => r.JobId != null && allJobIds.Contains(r.JobId.Value))
            .OrderBy(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<AIUsageSummary> GetSummaryAsync(DateTime from, DateTime to, Guid? workspaceId = null, CancellationToken cancellationToken = default)
    {
        await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
        var records = await context.AIUsageRecords
            .AsNoTracking()
            .Where(r => r.CreatedAt >= from && r.CreatedAt <= to)
            .Where(r => workspaceId == null || r.WorkspaceId == workspaceId)
            .ToListAsync(cancellationToken);

        return new AIUsageSummary(
            TotalEstimatedCostUsd: records.Sum(r => r.EstimatedCostUsd ?? 0m),
            TotalNanoAiu: records.Sum(r => r.NanoAiu ?? 0),
            TotalInputTokens: records.Sum(r => r.InputTokens ?? 0),
            TotalOutputTokens: records.Sum(r => r.OutputTokens ?? 0),
            TotalRecords: records.Count);
    }
}
