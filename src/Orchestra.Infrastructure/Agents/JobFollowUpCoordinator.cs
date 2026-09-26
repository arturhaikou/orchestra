using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Orchestra.Application.Agents.Services;
using StackExchange.Redis;

namespace Orchestra.Infrastructure.Agents;

public class JobFollowUpCoordinator(
    IConnectionMultiplexer redis,
    IServiceScopeFactory scopeFactory,
    ILogger<JobFollowUpCoordinator> logger) : IHostedService
{
    private ISubscriber? _subscriber;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _subscriber = redis.GetSubscriber();
        await _subscriber.SubscribeAsync(
            RedisChannel.Literal("job-follow-up"),
            HandleMessageAsync);

        logger.LogInformation("JobFollowUpCoordinator subscribed to Redis channel 'job-follow-up'.");
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_subscriber is not null)
            await _subscriber.UnsubscribeAsync(RedisChannel.Literal("job-follow-up"));
    }

    private async void HandleMessageAsync(RedisChannel channel, RedisValue message)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<FollowUpPayload>(message.ToString());
            if (payload is null) return;

            await using var scope = scopeFactory.CreateAsyncScope();
            var runtimeService = scope.ServiceProvider.GetRequiredService<IAgentRuntimeService>();

            await runtimeService.ExecuteFollowUpAsync(
                payload.JobId,
                payload.Message,
                cancellationToken: CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to execute follow-up job from Redis message: {Message}", message);
        }
    }

    private sealed record FollowUpPayload(Guid JobId, string Message);
}
