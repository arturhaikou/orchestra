using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Common.Interfaces;
using Orchestra.Domain.Entities;
using Orchestra.Domain.Enums;

namespace Orchestra.Infrastructure.Services;

public sealed class CostTrackingChatClientMiddleware : IChatClient
{
    private readonly IChatClient _inner;
    private readonly IAIUsageDataAccess _usageDataAccess;
    private readonly AIUsageContext _usageContext;
    private readonly AIUsageMetrics _metrics;
    private readonly string _modelId;
    private readonly AIUsageProvider _provider;
    private readonly ILogger<CostTrackingChatClientMiddleware> _logger;

    public CostTrackingChatClientMiddleware(
        IChatClient innerClient,
        IAIUsageDataAccess usageDataAccess,
        AIUsageContext usageContext,
        AIUsageMetrics metrics,
        string modelId,
        AIUsageProvider provider,
        ILogger<CostTrackingChatClientMiddleware> logger)
    {
        _inner = innerClient;
        _usageDataAccess = usageDataAccess;
        _usageContext = usageContext;
        _metrics = metrics;
        _modelId = modelId;
        _provider = provider;
        _logger = logger;
    }

    public object? GetService(Type serviceType, object? serviceKey = null)
        => serviceType == typeof(CostTrackingChatClientMiddleware) ? this : _inner.GetService(serviceType, serviceKey);

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var response = await _inner.GetResponseAsync(messages, options, cancellationToken);
        _ = TrackUsageAsync(response.Usage);
        return response;
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return _inner.GetStreamingResponseAsync(messages, options, cancellationToken);
    }

    private async Task TrackUsageAsync(UsageDetails? usage)
    {
        if (usage is null) return;

        try
        {
            var inputTokens = (long?)usage.InputTokenCount;
            var outputTokens = (long?)usage.OutputTokenCount;

            var estimatedCost = _provider == AIUsageProvider.Ollama
                ? 0m
                : ModelPricing.EstimateCost(_modelId, inputTokens, outputTokens);

            var record = AIUsageRecord.Create(
                model: _modelId,
                provider: _provider,
                jobId: _usageContext.JobId,
                agentId: _usageContext.AgentId,
                workspaceId: _usageContext.WorkspaceId,
                inputTokens: inputTokens,
                outputTokens: outputTokens,
                estimatedCostUsd: estimatedCost);

            await _usageDataAccess.CreateAsync(record);
            _metrics.Record(_modelId, _provider, inputTokens, outputTokens, durationMs: null, estimatedCost);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to track AI usage for model {Model}", _modelId);
        }
    }

    public void Dispose() => _inner.Dispose();
}
